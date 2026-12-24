using System.Net.Http.Headers;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Endpoints;

public static class EvidenceEndpoints
{
    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg"
    };

    public static RouteGroupBuilder MapEvidenceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:int}/evidence");

        group.MapGet("", async (
            int caseId,
            bool? includeArchived,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var exists = await db.Cases.AsNoTracking().AnyAsync(c => c.Id == caseId, ct);
            if (!exists)
            {
                return Results.NotFound();
            }

            var query = db.EvidenceFiles
                .AsNoTracking()
                .Where(e => e.CaseId == caseId);

            if (includeArchived != true)
            {
                query = query.Where(e => !e.IsArchived);
            }

            var items = await query
                .OrderBy(e => e.SortOrder)
                .ThenBy(e => e.Id)
                .ToListAsync(ct);

            return Results.Ok(items.Select(CaseDtoMapper.ToDto).ToList());
        }).RequireAuthorization();

        group.MapPost("", async (
            int caseId,
            HttpRequest request,
            CaseBoardDbContext db,
            IEvidenceStorage storage,
            Services.IOcrJobQueue ocrQueue,
            CancellationToken ct) =>
        {
            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is null)
            {
                return Results.NotFound();
            }

            if (!request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Multipart form data is required." });
            }

            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count == 0)
            {
                return Results.BadRequest(new { error = "At least one file must be uploaded." });
            }

            var isChatScreenshot = false;
            if (form.TryGetValue("isChatScreenshot", out var flagValues))
            {
                bool.TryParse(flagValues.FirstOrDefault(), out isChatScreenshot);
            }

            // Validate all files up front before writing anything to immutable storage
            foreach (var file in form.Files)
            {
                var ext = Path.GetExtension(file.FileName);
                if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.ContainsKey(ext))
                {
                    return Results.BadRequest(new
                    {
                        error = $"Unsupported file type '{file.FileName}'. Allowed: PDF, DOCX, PNG, JPG."
                    });
                }

                if (isChatScreenshot && !ImageExtensions.Contains(ext))
                {
                    return Results.BadRequest(new
                    {
                        error = $"Chat screenshots must be PNG or JPG images ('{file.FileName}')."
                    });
                }
            }

            var maxSortOrder = await db.EvidenceFiles
                .Where(e => e.CaseId == caseId)
                .Select(e => (int?)e.SortOrder)
                .MaxAsync(ct) ?? 0;

            var createdEntities = new List<EvidenceFile>();
            var now = DateTimeOffset.UtcNow;

            foreach (var file in form.Files)
            {
                var originalName = Path.GetFileName(file.FileName);
                var ext = Path.GetExtension(originalName);
                var contentType = AllowedExtensions[ext];

                await using var stream = file.OpenReadStream();
                var stored = await storage.SaveImmutableAsync(caseRecord.CaseNo, originalName, stream, ct);

                maxSortOrder++;
                var entity = new EvidenceFile
                {
                    CaseId = caseId,
                    OriginalFileName = originalName,
                    StorageRelativePath = stored.StorageRelativePath,
                    Sha256Hash = stored.Sha256Hash,
                    FileSize = stored.FileSize,
                    ContentType = contentType,
                    IsChatScreenshot = isChatScreenshot,
                    OcrStatus = isChatScreenshot ? OcrStatus.Pending : OcrStatus.None,
                    SortOrder = maxSortOrder,
                    IsArchived = false,
                    UploadedAt = now
                };

                db.EvidenceFiles.Add(entity);
                createdEntities.Add(entity);
            }

            caseRecord.UpdatedAt = now;
            await db.SaveChangesAsync(ct);

            var dtos = createdEntities.Select(CaseDtoMapper.ToDto).ToList();

            foreach (var entity in createdEntities)
            {
                if (entity.IsChatScreenshot)
                {
                    await ocrQueue.EnqueueAsync(new Services.OcrJob(caseId, entity.Id, ForceOverwrite: false), ct);
                }
            }

            return Results.Created($"/api/cases/{caseId}/evidence", dtos);
        })
        .RequireAuthorization(AppPolicies.EditorOnly)
        .DisableAntiforgery();

        group.MapDelete("/{evidenceId:int}", async (
            int caseId,
            int evidenceId,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var entity = await db.EvidenceFiles
                .FirstOrDefaultAsync(e => e.Id == evidenceId && e.CaseId == caseId, ct);

            if (entity is null)
            {
                return Results.NotFound();
            }

            // Logical soft-archive only: physical original on disk is NEVER modified or deleted
            entity.IsArchived = true;
            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = entity.Id, isArchived = true });
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapGet("/{evidenceId:int}/content", async (
            int caseId,
            int evidenceId,
            CaseBoardDbContext db,
            IEvidenceStorage storage,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var entity = await db.EvidenceFiles
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == evidenceId && e.CaseId == caseId, ct);

            if (entity is null)
            {
                return Results.NotFound();
            }

            var stream = await storage.OpenReadAsync(entity.StorageRelativePath, ct);
            if (stream is null)
            {
                return Results.NotFound();
            }

            var disposition = new ContentDispositionHeaderValue("inline")
            {
                FileNameStar = entity.OriginalFileName
            };
            httpContext.Response.Headers.ContentDisposition = disposition.ToString();

            return Results.File(stream, entity.ContentType, enableRangeProcessing: true);
        }).RequireAuthorization();

        group.MapGet("/{evidenceId:int}/download", async (
            int caseId,
            int evidenceId,
            CaseBoardDbContext db,
            IEvidenceStorage storage,
            CancellationToken ct) =>
        {
            var entity = await db.EvidenceFiles
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == evidenceId && e.CaseId == caseId, ct);

            if (entity is null)
            {
                return Results.NotFound();
            }

            var stream = await storage.OpenReadAsync(entity.StorageRelativePath, ct);
            if (stream is null)
            {
                return Results.NotFound();
            }

            return Results.File(
                stream,
                entity.ContentType,
                fileDownloadName: entity.OriginalFileName,
                enableRangeProcessing: true);
        }).RequireAuthorization();

        return group;
    }
}
