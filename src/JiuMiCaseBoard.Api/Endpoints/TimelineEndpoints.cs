using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Endpoints;

public sealed record UpsertTimelineEventRequest(
    DateOnly EventDate,
    string Description,
    int? LinkedEvidenceId,
    bool IsUrgent);

public static class TimelineEndpoints
{
    public static RouteGroupBuilder MapTimelineEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{caseId:int}/timeline");

        group.MapGet("", async (int caseId, CaseBoardDbContext db, CancellationToken ct) =>
        {
            var exists = await db.Cases.AsNoTracking().AnyAsync(c => c.Id == caseId, ct);
            if (!exists)
            {
                return Results.NotFound();
            }

            var events = await db.TimelineEvents
                .AsNoTracking()
                .Include(t => t.LinkedEvidence)
                .Where(t => t.CaseId == caseId)
                .OrderBy(t => t.EventDate)
                .ThenBy(t => t.Id)
                .ToListAsync(ct);

            return Results.Ok(events.Select(t => CaseDtoMapper.ToDto(t)).ToList());
        }).RequireAuthorization();

        group.MapPost("", async (
            int caseId,
            UpsertTimelineEventRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Description))
            {
                return Results.BadRequest(new { error = "Description is required." });
            }

            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is null)
            {
                return Results.NotFound();
            }

            string? linkedFileName = null;
            if (request.LinkedEvidenceId.HasValue)
            {
                var evidence = await db.EvidenceFiles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == request.LinkedEvidenceId.Value && e.CaseId == caseId, ct);
                if (evidence is null)
                {
                    return Results.BadRequest(new { error = "Linked evidence does not belong to this case." });
                }
                linkedFileName = evidence.OriginalFileName;
            }

            var now = DateTimeOffset.UtcNow;
            var entity = new TimelineEvent
            {
                CaseId = caseId,
                EventDate = request.EventDate,
                Description = request.Description.Trim(),
                LinkedEvidenceId = request.LinkedEvidenceId,
                IsUrgent = request.IsUrgent,
                CreatedAt = now
            };

            db.TimelineEvents.Add(entity);
            caseRecord.UpdatedAt = now;
            await db.SaveChangesAsync(ct);

            return Results.Created(
                $"/api/cases/{caseId}/timeline/{entity.Id}",
                CaseDtoMapper.ToDto(entity, linkedFileName));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPut("/{eventId:int}", async (
            int caseId,
            int eventId,
            UpsertTimelineEventRequest request,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Description))
            {
                return Results.BadRequest(new { error = "Description is required." });
            }

            var entity = await db.TimelineEvents
                .FirstOrDefaultAsync(t => t.Id == eventId && t.CaseId == caseId, ct);
            if (entity is null)
            {
                return Results.NotFound();
            }

            string? linkedFileName = null;
            if (request.LinkedEvidenceId.HasValue)
            {
                var evidence = await db.EvidenceFiles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Id == request.LinkedEvidenceId.Value && e.CaseId == caseId, ct);
                if (evidence is null)
                {
                    return Results.BadRequest(new { error = "Linked evidence does not belong to this case." });
                }
                linkedFileName = evidence.OriginalFileName;
            }

            entity.EventDate = request.EventDate;
            entity.Description = request.Description.Trim();
            entity.LinkedEvidenceId = request.LinkedEvidenceId;
            entity.IsUrgent = request.IsUrgent;

            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(CaseDtoMapper.ToDto(entity, linkedFileName));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapDelete("/{eventId:int}", async (
            int caseId,
            int eventId,
            CaseBoardDbContext db,
            CancellationToken ct) =>
        {
            var entity = await db.TimelineEvents
                .FirstOrDefaultAsync(t => t.Id == eventId && t.CaseId == caseId, ct);
            if (entity is null)
            {
                return Results.NotFound();
            }

            db.TimelineEvents.Remove(entity);
            var caseRecord = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseRecord is not null)
            {
                caseRecord.UpdatedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return group;
    }
}
