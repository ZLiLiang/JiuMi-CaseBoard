using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Endpoints;

public sealed record StageCountDto(CaseStage Stage, int Count);

public sealed record DashboardCaseItemDto(
    int Id,
    string CaseNo,
    string EmployeeName,
    string EmployeeCode,
    string Department,
    CaseCategory Category,
    CaseStage Stage,
    DateOnly? KeyDeadline,
    int? DaysUntilDeadline,
    bool IsUrgentDeadline,
    decimal? EstimatedSeverance,
    bool HasChatScreenshots,
    DateTimeOffset UpdatedAt);

public sealed record DashboardResponseDto(
    int ActiveCasesCount,
    int UrgentDeadlinesCount,
    int ClosedThisYearCount,
    decimal TotalActiveEstimatedSeverance,
    List<StageCountDto> StageDistribution,
    List<DashboardCaseItemDto> Cases);

public static class DashboardEndpoints
{
    private static readonly CaseStage[] CanonicalStages =
    [
        CaseStage.Intake,
        CaseStage.Investigation,
        CaseStage.Negotiation,
        CaseStage.Arbitration,
        CaseStage.Closed
    ];

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", async (CaseBoardDbContext db, CancellationToken ct) =>
        {
            var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
            var currentYear = today.Year;

            var cases = await db.Cases
                .AsNoTracking()
                .ToListAsync(ct);

            var chatCaseIds = (await db.EvidenceFiles
                .AsNoTracking()
                .Where(e => !e.IsArchived && e.IsChatScreenshot)
                .Select(e => e.CaseId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();

            var activeCases = cases.Where(c => c.Stage != CaseStage.Closed).ToList();
            var urgentThreshold = today.AddDays(7);

            var urgentDeadlinesCount = activeCases.Count(c =>
                c.KeyDeadline.HasValue && c.KeyDeadline.Value <= urgentThreshold);

            var closedThisYearCount = cases.Count(c =>
                c.Stage == CaseStage.Closed && c.UpdatedAt.UtcDateTime.Year == currentYear);

            var totalActiveEstimatedSeverance = activeCases.Sum(c => c.EstimatedSeverance ?? 0m);

            var stageDistribution = CanonicalStages
                .Select(stage => new StageCountDto(stage, cases.Count(c => c.Stage == stage)))
                .ToList();

            var items = cases
                .Select(c =>
                {
                    int? daysUntil = c.KeyDeadline.HasValue
                        ? c.KeyDeadline.Value.DayNumber - today.DayNumber
                        : null;
                    bool isUrgent = c.Stage != CaseStage.Closed
                        && daysUntil.HasValue
                        && daysUntil.Value <= 7;

                    return new DashboardCaseItemDto(
                        c.Id,
                        c.CaseNo,
                        c.EmployeeName,
                        c.EmployeeCode,
                        c.Department,
                        c.Category,
                        c.Stage,
                        c.KeyDeadline,
                        daysUntil,
                        isUrgent,
                        c.EstimatedSeverance,
                        chatCaseIds.Contains(c.Id),
                        c.UpdatedAt);
                })
                .OrderByDescending(c => c.IsUrgentDeadline)
                .ThenBy(c => c.Stage == CaseStage.Closed ? 1 : 0)
                .ThenBy(c => c.KeyDeadline ?? DateOnly.MaxValue)
                .ThenByDescending(c => c.UpdatedAt)
                .ToList();

            return Results.Ok(new DashboardResponseDto(
                activeCases.Count,
                urgentDeadlinesCount,
                closedThisYearCount,
                totalActiveEstimatedSeverance,
                stageDistribution,
                items));
        }).RequireAuthorization();

        app.MapPost("/api/demo/reset", async (DemoSeedService seedService, CancellationToken ct) =>
        {
            var result = await seedService.ResetDemoDataAsync(ct);
            return Results.Ok(result);
        }).RequireAuthorization(AppPolicies.EditorOnly);

        app.MapPost("/api/demo/clear", async (DemoSeedService seedService, CancellationToken ct) =>
        {
            await seedService.ClearAllDataAsync(ct);
            return Results.Ok(new { cleared = true });
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return app;
    }
}
