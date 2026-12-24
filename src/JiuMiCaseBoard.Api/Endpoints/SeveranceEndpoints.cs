using System.Text.Json;
using System.Text.Json.Serialization;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Options;
using JiuMiCaseBoard.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JiuMiCaseBoard.Api.Endpoints;

public sealed record SeveranceConfigDto(
    int Id,
    decimal LocalThreeTimesAvgWageCap,
    TenureRoundingRule DefaultRoundingRule,
    bool DefaultApplyWageCap,
    bool DefaultApplyTwelveYearCap,
    bool DefaultApplyNoticePayCap,
    DateTimeOffset UpdatedAt);

public sealed record UpdateSeveranceConfigRequest(
    decimal LocalThreeTimesAvgWageCap,
    TenureRoundingRule DefaultRoundingRule,
    bool DefaultApplyWageCap,
    bool DefaultApplyTwelveYearCap,
    bool DefaultApplyNoticePayCap);

public sealed record CalculateSeveranceRequest(
    decimal MonthlyWage,
    decimal TenureYears,
    SeveranceMode Mode = SeveranceMode.N,
    decimal? CustomMultiplier = null,
    TenureRoundingRule? RoundingRule = null,
    decimal? ThreeTimesAvgWageCap = null,
    bool? ApplyWageCap = null,
    bool? ApplyTwelveYearCap = null,
    bool? ApplyNoticePayCap = null,
    decimal CustomAdjustment = 0m,
    string? AdjustmentNote = null);

public sealed record CalculateSeveranceResponse(
    SeveranceCalculationInput Input,
    SeveranceCalculationResult Result);

public sealed record BackfillSeveranceResponse(
    CaseDetailDto Case,
    SeveranceSnapshot Snapshot);

public static class SeveranceEndpoints
{
    private static readonly JsonSerializerOptions SnapshotJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static IEndpointRouteBuilder MapSeveranceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/severance");

        group.MapGet("/config", async (
            CaseBoardDbContext db,
            IOptions<SeveranceDefaultsOptions> defaults,
            CancellationToken ct) =>
        {
            var config = await GetOrCreateConfigAsync(db, defaults.Value, ct);
            return Results.Ok(ToDto(config));
        }).RequireAuthorization();

        group.MapPut("/config", async (
            UpdateSeveranceConfigRequest request,
            CaseBoardDbContext db,
            IOptions<SeveranceDefaultsOptions> defaults,
            CancellationToken ct) =>
        {
            if (request.LocalThreeTimesAvgWageCap <= 0m)
            {
                return Results.BadRequest(new { error = "LocalThreeTimesAvgWageCap must be greater than zero." });
            }

            var config = await GetOrCreateConfigAsync(db, defaults.Value, ct);
            config.LocalThreeTimesAvgWageCap = request.LocalThreeTimesAvgWageCap;
            config.DefaultRoundingRule = request.DefaultRoundingRule;
            config.DefaultApplyWageCap = request.DefaultApplyWageCap;
            config.DefaultApplyTwelveYearCap = request.DefaultApplyTwelveYearCap;
            config.DefaultApplyNoticePayCap = request.DefaultApplyNoticePayCap;
            config.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(config));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        group.MapPost("/calculate", async (
            CalculateSeveranceRequest request,
            CaseBoardDbContext db,
            IOptions<SeveranceDefaultsOptions> defaults,
            CancellationToken ct) =>
        {
            var config = await GetOrCreateConfigAsync(db, defaults.Value, ct);
            var (input, validationError) = BuildAndValidateInput(request, config);
            if (validationError is not null || input is null)
            {
                return Results.BadRequest(new { error = validationError });
            }

            var result = SeveranceCalculator.Calculate(input);
            return Results.Ok(new CalculateSeveranceResponse(input, result));
        }).RequireAuthorization();

        app.MapPost("/api/cases/{caseId:int}/severance/backfill", async (
            int caseId,
            CalculateSeveranceRequest request,
            CaseBoardDbContext db,
            IOptions<SeveranceDefaultsOptions> defaults,
            CancellationToken ct) =>
        {
            var caseEntity = await db.Cases.FirstOrDefaultAsync(c => c.Id == caseId, ct);
            if (caseEntity is null)
            {
                return Results.NotFound();
            }

            var config = await GetOrCreateConfigAsync(db, defaults.Value, ct);
            var (input, validationError) = BuildAndValidateInput(request, config);
            if (validationError is not null || input is null)
            {
                return Results.BadRequest(new { error = validationError });
            }

            var result = SeveranceCalculator.Calculate(input);
            var now = DateTimeOffset.UtcNow;
            var snapshot = new SeveranceSnapshot(input, result, now);

            caseEntity.EstimatedSeverance = result.GrandTotal;
            caseEntity.SeveranceSnapshotJson = JsonSerializer.Serialize(snapshot, SnapshotJsonOptions);
            caseEntity.UpdatedAt = now;

            await db.SaveChangesAsync(ct);

            var detail = await CaseEndpoints.LoadCaseDetailAsync(db, caseId, ct);
            return detail is null
                ? Results.NotFound()
                : Results.Ok(new BackfillSeveranceResponse(detail, snapshot));
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return app;
    }

    private static async Task<SeveranceConfig> GetOrCreateConfigAsync(
        CaseBoardDbContext db,
        SeveranceDefaultsOptions defaults,
        CancellationToken ct)
    {
        var config = await db.SeveranceConfigs.OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
        if (config is not null)
        {
            return config;
        }

        config = new SeveranceConfig
        {
            LocalThreeTimesAvgWageCap = defaults.LocalThreeTimesAvgWageCap > 0m ? defaults.LocalThreeTimesAvgWageCap : 36000m,
            DefaultRoundingRule = defaults.DefaultRoundingRule,
            DefaultApplyWageCap = defaults.DefaultApplyWageCap,
            DefaultApplyTwelveYearCap = defaults.DefaultApplyTwelveYearCap,
            DefaultApplyNoticePayCap = defaults.DefaultApplyNoticePayCap,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.SeveranceConfigs.Add(config);
        await db.SaveChangesAsync(ct);
        return config;
    }

    private static (SeveranceCalculationInput? Input, string? Error) BuildAndValidateInput(
        CalculateSeveranceRequest request,
        SeveranceConfig config)
    {
        if (request.MonthlyWage < 0m)
        {
            return (null, "MonthlyWage must be non-negative.");
        }

        if (request.TenureYears < 0m)
        {
            return (null, "TenureYears must be non-negative.");
        }

        var wageCap = request.ThreeTimesAvgWageCap ?? config.LocalThreeTimesAvgWageCap;
        if (wageCap < 0m)
        {
            return (null, "ThreeTimesAvgWageCap must be non-negative.");
        }

        if (request.Mode == SeveranceMode.Custom && (!request.CustomMultiplier.HasValue || request.CustomMultiplier.Value < 0m))
        {
            return (null, "CustomMultiplier must be provided and non-negative for Custom mode.");
        }

        var input = new SeveranceCalculationInput(
            MonthlyWage: request.MonthlyWage,
            TenureYears: request.TenureYears,
            Mode: request.Mode,
            CustomMultiplier: request.CustomMultiplier,
            RoundingRule: request.RoundingRule ?? config.DefaultRoundingRule,
            ThreeTimesAvgWageCap: wageCap,
            ApplyWageCap: request.ApplyWageCap ?? config.DefaultApplyWageCap,
            ApplyTwelveYearCap: request.ApplyTwelveYearCap ?? config.DefaultApplyTwelveYearCap,
            ApplyNoticePayCap: request.ApplyNoticePayCap ?? config.DefaultApplyNoticePayCap,
            CustomAdjustment: request.CustomAdjustment,
            AdjustmentNote: request.AdjustmentNote);

        return (input, null);
    }

    private static SeveranceConfigDto ToDto(SeveranceConfig config) =>
        new(
            config.Id,
            config.LocalThreeTimesAvgWageCap,
            config.DefaultRoundingRule,
            config.DefaultApplyWageCap,
            config.DefaultApplyTwelveYearCap,
            config.DefaultApplyNoticePayCap,
            config.UpdatedAt);
}
