using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Endpoints;

public static class CaseEndpoints
{
    public static RouteGroupBuilder MapCaseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases");

        group.MapGet("", async (CaseStage? stage, CaseBoardDbContext db, CancellationToken ct) =>
        {
            var query = db.Cases.AsNoTracking();
            if (stage.HasValue)
            {
                query = query.Where(c => c.Stage == stage.Value);
            }

            var cases = await query
                .Select(c => new CaseSummaryDto(
                    c.Id,
                    c.CaseNo,
                    c.EmployeeName,
                    c.EmployeeCode,
                    c.TenureYears,
                    c.Department,
                    c.Category,
                    c.Stage,
                    c.KeyDeadline,
                    c.EstimatedSeverance,
                    c.Summary,
                    c.EvidenceFiles.Count(e => !e.IsArchived),
                    c.EvidenceFiles.Count(e => !e.IsArchived && e.IsChatScreenshot),
                    c.TimelineEvents.Count,
                    c.CreatedAt,
                    c.UpdatedAt))
                .ToListAsync(ct);

            // Order in memory for DateTimeOffset compatibility across SQLite and SQL Server
            var ordered = cases.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).ToList();
            return Results.Ok(ordered);
        }).RequireAuthorization();

        group.MapGet("/{id:int}", async (int id, CaseBoardDbContext db, CancellationToken ct) =>
        {
            var detail = await LoadCaseDetailAsync(db, id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).RequireAuthorization();

        group.MapPost("", async (
            CreateCaseRequest request,
            CaseBoardDbContext db,
            CaseNumberGenerator numberGenerator,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.EmployeeName))
            {
                return Results.BadRequest(new { error = "EmployeeName is required." });
            }

            if (request.TenureYears < 0)
            {
                return Results.BadRequest(new { error = "TenureYears must be non-negative." });
            }

            var now = DateTimeOffset.UtcNow;
            var entity = await numberGenerator.ExecuteWithNextCaseNoAsync(db, now.Year, async caseNo =>
            {
                var record = new CaseRecord
                {
                    CaseNo = caseNo,
                    EmployeeName = request.EmployeeName.Trim(),
                    EmployeeCode = request.EmployeeCode?.Trim() ?? string.Empty,
                    TenureYears = request.TenureYears,
                    Department = request.Department?.Trim() ?? string.Empty,
                    Category = request.Category,
                    Stage = request.Stage,
                    KeyDeadline = request.KeyDeadline,
                    Summary = request.Summary?.Trim() ?? string.Empty,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                db.Cases.Add(record);
                await db.SaveChangesAsync(ct);
                return record;
            }, ct);

            var detail = await LoadCaseDetailAsync(db, entity.Id, ct);
            return Results.Created($"/api/cases/{entity.Id}", detail);
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPut("/{id:int}", async (
            int id,
            UpdateCaseRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.EmployeeName))
            {
                return Results.BadRequest(new { error = "EmployeeName is required." });
            }

            if (request.TenureYears < 0)
            {
                return Results.BadRequest(new { error = "TenureYears must be non-negative." });
            }

            var entity = await db.Cases.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (entity is null)
            {
                return Results.NotFound();
            }

            entity.EmployeeName = request.EmployeeName.Trim();
            entity.EmployeeCode = request.EmployeeCode?.Trim() ?? string.Empty;
            entity.TenureYears = request.TenureYears;
            entity.Department = request.Department?.Trim() ?? string.Empty;
            entity.Category = request.Category;
            entity.Stage = request.Stage;
            entity.KeyDeadline = request.KeyDeadline;
            entity.Summary = request.Summary?.Trim() ?? string.Empty;
            entity.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);

            var detail = await LoadCaseDetailAsync(db, entity.Id, ct);
            return Results.Ok(detail);
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPatch("/{id:int}/stage", async (
            int id,
            UpdateCaseStageRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var entity = await db.Cases.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (entity is null)
            {
                return Results.NotFound();
            }

            entity.Stage = request.Stage;
            entity.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            var evidenceCount = await db.EvidenceFiles.CountAsync(e => e.CaseId == id && !e.IsArchived, ct);
            var chatCount = await db.EvidenceFiles.CountAsync(e => e.CaseId == id && !e.IsArchived && e.IsChatScreenshot, ct);
            var timelineCount = await db.TimelineEvents.CountAsync(t => t.CaseId == id, ct);

            return Results.Ok(CaseDtoMapper.ToSummary(entity, evidenceCount, chatCount, timelineCount));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return group;
    }

    internal static async Task<CaseDetailDto?> LoadCaseDetailAsync(
        CaseBoardDbContext db,
        int id,
        CancellationToken ct)
    {
        var entity = await db.Cases
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        if (entity is null)
        {
            return null;
        }

        var evidenceFiles = await db.EvidenceFiles
            .AsNoTracking()
            .Where(e => e.CaseId == id && !e.IsArchived)
            .OrderBy(e => e.SortOrder)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

        var timelineEvents = await db.TimelineEvents
            .AsNoTracking()
            .Include(t => t.LinkedEvidence)
            .Where(t => t.CaseId == id)
            .OrderBy(t => t.EventDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        return new CaseDetailDto(
            entity.Id,
            entity.CaseNo,
            entity.EmployeeName,
            entity.EmployeeCode,
            entity.TenureYears,
            entity.Department,
            entity.Category,
            entity.Stage,
            entity.KeyDeadline,
            entity.EstimatedSeverance,
            entity.SeveranceSnapshotJson,
            entity.Summary,
            entity.CreatedAt,
            entity.UpdatedAt,
            timelineEvents.Select(t => CaseDtoMapper.ToDto(t)).ToList(),
            evidenceFiles.Select(CaseDtoMapper.ToDto).ToList());
    }
}
