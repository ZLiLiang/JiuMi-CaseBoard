using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Endpoints;

public sealed record ChatOcrMessageDto(
    int Id,
    int CaseId,
    int EvidenceFileId,
    int SequenceNo,
    SpeakerRole SpeakerRole,
    string? MessageTimeText,
    string TextContent,
    double Confidence,
    string BboxJson,
    bool IsHumanEdited);

public sealed record OcrWorkbenchDto(
    int CaseId,
    string CaseNo,
    string EmployeeName,
    List<EvidenceFileDto> Screenshots,
    List<ChatOcrMessageDto> Messages);

public sealed record ReorderScreenshotsRequest(List<int> EvidenceFileIds);

public sealed record RerunOcrRequest(bool ForceOverwrite = false);

public sealed record UpdateOcrMessageRequest(
    string TextContent,
    SpeakerRole SpeakerRole,
    string? MessageTimeText);

public sealed record CreateOcrMessageRequest(
    int EvidenceFileId,
    SpeakerRole SpeakerRole,
    string TextContent,
    string? MessageTimeText,
    int? InsertAfterSequenceNo);

public static class OcrEndpoints
{
    public static RouteGroupBuilder MapOcrEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:int}/ocr");

        group.MapGet("/workbench", async (
            int caseId,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var caseRecord = await db.Cases
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == caseId, ct);

            if (caseRecord is null)
            {
                return Results.NotFound();
            }

            var screenshots = await db.EvidenceFiles
                .AsNoTracking()
                .Where(e => e.CaseId == caseId && e.IsChatScreenshot && !e.IsArchived)
                .OrderBy(e => e.SortOrder)
                .ThenBy(e => e.Id)
                .ToListAsync(ct);

            var screenshotOrderLookup = screenshots
                .Select((s, idx) => (s.Id, Order: idx))
                .ToDictionary(x => x.Id, x => x.Order);

            var activeIds = screenshotOrderLookup.Keys.ToList();

            var rawMessages = activeIds.Count == 0
                ? []
                : await db.ChatOcrMessages
                    .AsNoTracking()
                    .Where(m => m.CaseId == caseId && !m.IsDeleted && activeIds.Contains(m.EvidenceFileId))
                    .ToListAsync(ct);

            var orderedMessages = rawMessages
                .OrderBy(m => screenshotOrderLookup[m.EvidenceFileId])
                .ThenBy(m => m.SequenceNo)
                .ThenBy(m => m.Id)
                .Select(ToDto)
                .ToList();

            var dto = new OcrWorkbenchDto(
                caseRecord.Id,
                caseRecord.CaseNo,
                caseRecord.EmployeeName,
                screenshots.Select(CaseDtoMapper.ToDto).ToList(),
                orderedMessages);

            return Results.Ok(dto);
        }).RequireAuthorization();

        group.MapPut("/screenshots/reorder", async (
            int caseId,
            ReorderScreenshotsRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is null)
            {
                return Results.NotFound();
            }

            if (request.EvidenceFileIds is null || request.EvidenceFileIds.Count == 0)
            {
                return Results.BadRequest(new { error = "EvidenceFileIds must be provided." });
            }

            var screenshots = await db.EvidenceFiles
                .Where(e => e.CaseId == caseId && e.IsChatScreenshot && !e.IsArchived)
                .OrderBy(e => e.SortOrder)
                .ThenBy(e => e.Id)
                .ToListAsync(ct);

            var byId = screenshots.ToDictionary(s => s.Id);
            var nextOrder = 1;
            var assigned = new HashSet<int>();

            foreach (var id in request.EvidenceFileIds)
            {
                if (byId.TryGetValue(id, out var entity) && assigned.Add(id))
                {
                    entity.SortOrder = nextOrder++;
                }
            }

            foreach (var remaining in screenshots.Where(s => !assigned.Contains(s.Id)))
            {
                remaining.SortOrder = nextOrder++;
            }

            caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);

            var ordered = screenshots
                .OrderBy(s => s.SortOrder)
                .ThenBy(s => s.Id)
                .Select(CaseDtoMapper.ToDto)
                .ToList();

            return Results.Ok(ordered);
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPost("/screenshots/{evidenceId:int}/rerun", async (
            int caseId,
            int evidenceId,
            RerunOcrRequest? request,
            CaseBoardDbContext db,
            IOcrJobQueue ocrQueue,
            CancellationToken ct) =>
        {
            var evidence = await db.EvidenceFiles
                .FirstOrDefaultAsync(
                    e => e.Id == evidenceId && e.CaseId == caseId && e.IsChatScreenshot && !e.IsArchived,
                    ct);

            if (evidence is null)
            {
                return Results.NotFound();
            }

            var forceOverwrite = request?.ForceOverwrite ?? false;
            evidence.OcrStatus = OcrStatus.Pending;
            evidence.OcrError = null;
            await db.SaveChangesAsync(ct);

            await ocrQueue.EnqueueAsync(new OcrJob(caseId, evidenceId, forceOverwrite), ct);

            return Results.Accepted(
                $"/api/cases/{caseId}/ocr/workbench",
                new { evidenceId, ocrStatus = OcrStatus.Pending, forceOverwrite });
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPut("/messages/{messageId:int}", async (
            int caseId,
            int messageId,
            UpdateOcrMessageRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.TextContent))
            {
                return Results.BadRequest(new { error = "TextContent is required." });
            }

            var message = await db.ChatOcrMessages
                .FirstOrDefaultAsync(m => m.Id == messageId && m.CaseId == caseId && !m.IsDeleted, ct);

            if (message is null)
            {
                return Results.NotFound();
            }

            message.TextContent = request.TextContent.Trim();
            message.SpeakerRole = request.SpeakerRole;
            message.MessageTimeText = string.IsNullOrWhiteSpace(request.MessageTimeText)
                ? (request.SpeakerRole == SpeakerRole.Timestamp ? message.TextContent : null)
                : request.MessageTimeText.Trim();
            message.IsHumanEdited = true;

            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(message));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapDelete("/messages/{messageId:int}", async (
            int caseId,
            int messageId,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var message = await db.ChatOcrMessages
                .FirstOrDefaultAsync(m => m.Id == messageId && m.CaseId == caseId && !m.IsDeleted, ct);

            if (message is null)
            {
                return Results.NotFound();
            }

            message.IsDeleted = true;
            message.IsHumanEdited = true;

            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = message.Id, isDeleted = true });
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPost("/messages", async (
            int caseId,
            CreateOcrMessageRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.TextContent))
            {
                return Results.BadRequest(new { error = "TextContent is required." });
            }

            var evidenceExists = await db.EvidenceFiles
                .AsNoTracking()
                .AnyAsync(e => e.Id == request.EvidenceFileId && e.CaseId == caseId && e.IsChatScreenshot && !e.IsArchived, ct);

            if (!evidenceExists)
            {
                return Results.NotFound(new { error = "Target chat screenshot not found." });
            }

            var existingForShot = await db.ChatOcrMessages
                .Where(m => m.CaseId == caseId && m.EvidenceFileId == request.EvidenceFileId)
                .OrderBy(m => m.SequenceNo)
                .ToListAsync(ct);

            int nextSeq;
            if (request.InsertAfterSequenceNo.HasValue)
            {
                nextSeq = request.InsertAfterSequenceNo.Value + 1;
                foreach (var msg in existingForShot.Where(m => m.SequenceNo >= nextSeq))
                {
                    msg.SequenceNo += 1;
                }
            }
            else
            {
                nextSeq = existingForShot.Count == 0 ? 1 : existingForShot.Max(m => m.SequenceNo) + 1;
            }

            var trimmed = request.TextContent.Trim();
            var entity = new ChatOcrMessage
            {
                CaseId = caseId,
                EvidenceFileId = request.EvidenceFileId,
                SequenceNo = nextSeq,
                SpeakerRole = request.SpeakerRole,
                MessageTimeText = string.IsNullOrWhiteSpace(request.MessageTimeText)
                    ? (request.SpeakerRole == SpeakerRole.Timestamp ? trimmed : null)
                    : request.MessageTimeText.Trim(),
                TextContent = trimmed,
                Confidence = 1.0,
                BboxJson = "{\"x\":0,\"y\":0,\"w\":0,\"h\":0}",
                IsHumanEdited = true,
                IsDeleted = false
            };

            db.ChatOcrMessages.Add(entity);

            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/cases/{caseId}/ocr/messages/{entity.Id}", ToDto(entity));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return group;
    }

    private static ChatOcrMessageDto ToDto(ChatOcrMessage m) =>
        new(
            m.Id,
            m.CaseId,
            m.EvidenceFileId,
            m.SequenceNo,
            m.SpeakerRole,
            m.MessageTimeText,
            m.TextContent,
            m.Confidence,
            m.BboxJson,
            m.IsHumanEdited);
}
