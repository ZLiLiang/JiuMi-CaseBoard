using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Services;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JiuMiCaseBoard.Tests;

public class SeveranceApiTests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(
        CaseBoardTestFactory factory,
        string username,
        string password)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    [Fact]
    public async Task Config_InitializesFromConfiguration_PersistsEditorUpdates_AndBlocksViewer()
    {
        using var factory = new CaseBoardTestFactory(new Dictionary<string, string?>
        {
            ["SeveranceDefaults:LocalThreeTimesAvgWageCap"] = "38500",
            ["SeveranceDefaults:DefaultRoundingRule"] = "StatutoryHalfYear",
            ["SeveranceDefaults:DefaultApplyWageCap"] = "true",
            ["SeveranceDefaults:DefaultApplyTwelveYearCap"] = "true",
            ["SeveranceDefaults:DefaultApplyNoticePayCap"] = "false"
        });

        using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var unauthResp = await anon.GetAsync("/api/severance/config");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        // Initialized from configuration
        var getResp = await viewer.GetAsync("/api/severance/config");
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var initial = await getResp.Content.ReadFromJsonAsync<SeveranceConfigPayload>(JsonOpts);
        Assert.NotNull(initial);
        Assert.Equal(38500m, initial.LocalThreeTimesAvgWageCap);
        Assert.Equal(TenureRoundingRule.StatutoryHalfYear, initial.DefaultRoundingRule);
        Assert.True(initial.DefaultApplyWageCap);
        Assert.True(initial.DefaultApplyTwelveYearCap);
        Assert.False(initial.DefaultApplyNoticePayCap);

        // Viewer cannot update config
        var viewerPut = await viewer.PutAsJsonAsync("/api/severance/config", new
        {
            localThreeTimesAvgWageCap = 42000m,
            defaultRoundingRule = "Ceiling",
            defaultApplyWageCap = false,
            defaultApplyTwelveYearCap = false,
            defaultApplyNoticePayCap = true
        });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPut.StatusCode);

        // Editor updates config
        var editorPut = await editor.PutAsJsonAsync("/api/severance/config", new
        {
            localThreeTimesAvgWageCap = 42000m,
            defaultRoundingRule = "Exact",
            defaultApplyWageCap = true,
            defaultApplyTwelveYearCap = false,
            defaultApplyNoticePayCap = true
        });
        Assert.Equal(HttpStatusCode.OK, editorPut.StatusCode);
        var updated = await editorPut.Content.ReadFromJsonAsync<SeveranceConfigPayload>(JsonOpts);
        Assert.NotNull(updated);
        Assert.Equal(42000m, updated.LocalThreeTimesAvgWageCap);
        Assert.Equal(TenureRoundingRule.Exact, updated.DefaultRoundingRule);
        Assert.False(updated.DefaultApplyTwelveYearCap);
        Assert.True(updated.DefaultApplyNoticePayCap);

        // Persisted on subsequent GET
        var reloaded = await viewer.GetFromJsonAsync<SeveranceConfigPayload>("/api/severance/config", JsonOpts);
        Assert.NotNull(reloaded);
        Assert.Equal(42000m, reloaded.LocalThreeTimesAvgWageCap);
        Assert.Equal(TenureRoundingRule.Exact, reloaded.DefaultRoundingRule);
        Assert.False(reloaded.DefaultApplyTwelveYearCap);
        Assert.True(reloaded.DefaultApplyNoticePayCap);
    }

    [Fact]
    public async Task Calculate_UsesPersistedDefaultsForOmittedFields_AndReturnsBreakdown()
    {
        using var factory = new CaseBoardTestFactory(new Dictionary<string, string?>
        {
            ["SeveranceDefaults:LocalThreeTimesAvgWageCap"] = "30000",
            ["SeveranceDefaults:DefaultRoundingRule"] = "StatutoryHalfYear",
            ["SeveranceDefaults:DefaultApplyWageCap"] = "true",
            ["SeveranceDefaults:DefaultApplyTwelveYearCap"] = "true",
            ["SeveranceDefaults:DefaultApplyNoticePayCap"] = "false"
        });

        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var calcResp = await viewer.PostAsJsonAsync("/api/severance/calculate", new
        {
            monthlyWage = 40000m,
            tenureYears = 3.49m,
            mode = "NPlusOne",
            customAdjustment = 2000m,
            adjustmentNote = "Signing bonus"
        });

        Assert.Equal(HttpStatusCode.OK, calcResp.StatusCode);
        var payload = await calcResp.Content.ReadFromJsonAsync<CalculateResponsePayload>(JsonOpts);
        Assert.NotNull(payload);
        // 3.49 -> 3.5; wage capped to 30,000 -> statutory = 105,000; notice pay uncapped = 40,000; adjustment = +2,000 -> 147,000
        Assert.Equal(3.5m, payload.Result.EffectiveTenureN);
        Assert.Equal(30000m, payload.Result.EffectiveBaseWage);
        Assert.Equal(105000m, payload.Result.StatutorySeverance);
        Assert.Equal(40000m, payload.Result.NoticePay);
        Assert.Equal(147000m, payload.Result.GrandTotal);
        Assert.Equal(3, payload.Result.BreakdownItems.Count);
    }

    [Fact]
    public async Task Backfill_UpdatesCaseSeveranceAndSnapshotJson_RoundTripsOnReload_AndBlocksViewer()
    {
        using var factory = new CaseBoardTestFactory();
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        // Create a case
        var createResp = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Chen Hao",
            employeeCode = "EMP-050",
            tenureYears = 4.5m,
            department = "Finance",
            category = "MutualSeparation",
            stage = "Negotiation",
            keyDeadline = (string?)null,
            summary = "Severance negotiation"
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(created);
        Assert.Null(created.EstimatedSeverance);
        Assert.Null(created.SeveranceSnapshotJson);

        var backfillPayload = new
        {
            monthlyWage = 45000m,
            tenureYears = 4.5m,
            mode = "NPlusOne",
            roundingRule = "StatutoryHalfYear",
            threeTimesAvgWageCap = 36000m,
            applyWageCap = true,
            applyTwelveYearCap = true,
            applyNoticePayCap = false,
            customAdjustment = 5000m,
            adjustmentNote = "Transition support"
        };

        // Viewer is blocked from backfilling
        var viewerBackfill = await viewer.PostAsJsonAsync($"/api/cases/{created.Id}/severance/backfill", backfillPayload);
        Assert.Equal(HttpStatusCode.Forbidden, viewerBackfill.StatusCode);

        // Non-existent case returns 404
        var missingBackfill = await editor.PostAsJsonAsync("/api/cases/99999/severance/backfill", backfillPayload);
        Assert.Equal(HttpStatusCode.NotFound, missingBackfill.StatusCode);

        // Editor backfills case
        var backfillResp = await editor.PostAsJsonAsync($"/api/cases/{created.Id}/severance/backfill", backfillPayload);
        Assert.Equal(HttpStatusCode.OK, backfillResp.StatusCode);
        var backfillResult = await backfillResp.Content.ReadFromJsonAsync<BackfillResponsePayload>(JsonOpts);
        Assert.NotNull(backfillResult);

        // 4.5 -> 5.0; statutory = 36,000 * 5 = 180,000; noticePay = 45,000; custom = 5,000; total = 230,000
        Assert.Equal(230000m, backfillResult.Case.EstimatedSeverance);
        Assert.Equal(230000m, backfillResult.Snapshot.Result.GrandTotal);
        Assert.False(string.IsNullOrWhiteSpace(backfillResult.Case.SeveranceSnapshotJson));

        // Reopen case via GET /api/cases/{id} and verify exact snapshot round-trip
        var reloaded = await viewer.GetFromJsonAsync<CaseDetailPayload>($"/api/cases/{created.Id}", JsonOpts);
        Assert.NotNull(reloaded);
        Assert.Equal(230000m, reloaded.EstimatedSeverance);
        Assert.NotNull(reloaded.SeveranceSnapshotJson);

        var restoredSnapshot = JsonSerializer.Deserialize<SeveranceSnapshot>(reloaded.SeveranceSnapshotJson, JsonOpts);
        Assert.NotNull(restoredSnapshot);
        Assert.Equal(45000m, restoredSnapshot.Input.MonthlyWage);
        Assert.Equal(4.5m, restoredSnapshot.Input.TenureYears);
        Assert.Equal(SeveranceMode.NPlusOne, restoredSnapshot.Input.Mode);
        Assert.Equal(5000m, restoredSnapshot.Input.CustomAdjustment);
        Assert.Equal("Transition support", restoredSnapshot.Input.AdjustmentNote);
        Assert.Equal(230000m, restoredSnapshot.Result.GrandTotal);
        Assert.Equal(180000m, restoredSnapshot.Result.StatutorySeverance);
        Assert.Equal(45000m, restoredSnapshot.Result.NoticePay);
    }

    private sealed record SeveranceConfigPayload(
        int Id,
        decimal LocalThreeTimesAvgWageCap,
        TenureRoundingRule DefaultRoundingRule,
        bool DefaultApplyWageCap,
        bool DefaultApplyTwelveYearCap,
        bool DefaultApplyNoticePayCap,
        DateTimeOffset UpdatedAt);

    private sealed record CalculateResponsePayload(
        SeveranceCalculationInput Input,
        SeveranceCalculationResult Result);

    private sealed record BackfillResponsePayload(
        CaseDetailPayload Case,
        SeveranceSnapshot Snapshot);

    private sealed record CaseDetailPayload(
        int Id,
        string CaseNo,
        string EmployeeName,
        decimal TenureYears,
        decimal? EstimatedSeverance,
        string? SeveranceSnapshotJson,
        DateTimeOffset UpdatedAt);
}
