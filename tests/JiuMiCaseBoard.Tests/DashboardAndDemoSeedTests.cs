using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace JiuMiCaseBoard.Tests;

public class DashboardAndDemoSeedTests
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
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        resp.EnsureSuccessStatusCode();
        return client;
    }

    [Fact]
    public async Task FirstBootAutoSeed_Creates4SyntheticCases_3MockWeChatPngs_AndAccurateDashboardKpis()
    {
        using var factory = new CaseBoardTestFactory(new Dictionary<string, string?>
        {
            ["DemoSeed:AutoSeedOnEmpty"] = "true"
        });
        using var client = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");

        var dashResp = await client.GetAsync("/api/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);

        var dash = await dashResp.Content.ReadFromJsonAsync<DashboardResponseDto>(JsonOpts);
        Assert.NotNull(dash);

        // 4 seeded cases: Investigation (urgent), Negotiation (urgent), Arbitration, Closed (this year)
        Assert.Equal(4, dash.Cases.Count);
        Assert.Equal(3, dash.ActiveCasesCount);
        Assert.Equal(2, dash.UrgentDeadlinesCount);
        Assert.Equal(1, dash.ClosedThisYearCount);

        var expectedActiveSeverance = dash.Cases
            .Where(c => c.Stage != CaseStage.Closed)
            .Sum(c => c.EstimatedSeverance ?? 0m);
        Assert.True(expectedActiveSeverance > 0m);
        Assert.Equal(expectedActiveSeverance, dash.TotalActiveEstimatedSeverance);

        // All 5 canonical stages present
        Assert.Equal(5, dash.StageDistribution.Count);
        Assert.Equal(0, dash.StageDistribution.Single(s => s.Stage == CaseStage.Intake).Count);
        Assert.Equal(1, dash.StageDistribution.Single(s => s.Stage == CaseStage.Investigation).Count);
        Assert.Equal(1, dash.StageDistribution.Single(s => s.Stage == CaseStage.Negotiation).Count);
        Assert.Equal(1, dash.StageDistribution.Single(s => s.Stage == CaseStage.Arbitration).Count);
        Assert.Equal(1, dash.StageDistribution.Single(s => s.Stage == CaseStage.Closed).Count);

        // Verify urgent deadlines on Investigation and Negotiation
        var investigationCase = dash.Cases.Single(c => c.Stage == CaseStage.Investigation);
        var negotiationCase = dash.Cases.Single(c => c.Stage == CaseStage.Negotiation);
        Assert.True(investigationCase.IsUrgentDeadline);
        Assert.True(investigationCase.DaysUntilDeadline is >= 0 and <= 7);
        Assert.True(investigationCase.HasChatScreenshots);
        Assert.True(negotiationCase.IsUrgentDeadline);
        Assert.True(negotiationCase.DaysUntilDeadline is >= 0 and <= 7);

        // Verify 3 mock WeChat PNGs on the Investigation case with valid SHA-256 and pre-indexed OCR messages
        var ocrResp = await client.GetAsync($"/api/cases/{investigationCase.Id}/ocr/workbench");
        Assert.Equal(HttpStatusCode.OK, ocrResp.StatusCode);
        using var ocrDoc = JsonDocument.Parse(await ocrResp.Content.ReadAsStringAsync());
        var screenshots = ocrDoc.RootElement.GetProperty("screenshots");
        Assert.Equal(3, screenshots.GetArrayLength());

        var messages = ocrDoc.RootElement.GetProperty("messages");
        Assert.True(messages.GetArrayLength() >= 6);

        // Verify each PNG exists on disk, has PNG magic header, and matches recorded SHA-256
        foreach (var shot in screenshots.EnumerateArray())
        {
            Assert.Equal("Completed", shot.GetProperty("ocrStatus").GetString());
            var relPath = shot.GetProperty("storageRelativePath").GetString()!;
            var expectedHash = shot.GetProperty("sha256Hash").GetString()!;
            var fullPath = Path.Combine(factory.EvidenceRoot, relPath);
            Assert.True(File.Exists(fullPath), $"Expected seeded screenshot at {fullPath}");

            var bytes = await File.ReadAllBytesAsync(fullPath);
            // PNG magic bytes: 89 50 4E 47 0D 0A 1A 0A
            Assert.True(bytes.Length > 100);
            Assert.Equal(0x89, bytes[0]);
            Assert.Equal(0x50, bytes[1]);
            Assert.Equal(0x4E, bytes[2]);
            Assert.Equal(0x47, bytes[3]);

            var actualHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            Assert.Equal(expectedHash, actualHash);
        }
    }

    [Fact]
    public async Task DemoClearAndReset_WorkForEditor_AndReturn403ForViewer()
    {
        using var factory = new CaseBoardTestFactory(new Dictionary<string, string?>
        {
            ["DemoSeed:AutoSeedOnEmpty"] = "true"
        });
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        // Viewer is blocked on both clear and reset
        var viewerClear = await viewer.PostAsync("/api/demo/clear", null);
        Assert.Equal(HttpStatusCode.Forbidden, viewerClear.StatusCode);

        var viewerReset = await viewer.PostAsync("/api/demo/reset", null);
        Assert.Equal(HttpStatusCode.Forbidden, viewerReset.StatusCode);

        // Editor clears all data
        var clearResp = await editor.PostAsync("/api/demo/clear", null);
        Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);

        var emptyDash = await editor.GetFromJsonAsync<DashboardResponseDto>("/api/dashboard", JsonOpts);
        Assert.NotNull(emptyDash);
        Assert.Empty(emptyDash.Cases);
        Assert.Equal(0, emptyDash.ActiveCasesCount);
        Assert.Equal(0, emptyDash.UrgentDeadlinesCount);
        Assert.Equal(0, emptyDash.ClosedThisYearCount);
        Assert.Equal(0m, emptyDash.TotalActiveEstimatedSeverance);

        // Managed storage directory should have no files left
        var remainingFiles = Directory.Exists(factory.EvidenceRoot)
            ? Directory.EnumerateFiles(factory.EvidenceRoot, "*", SearchOption.AllDirectories).ToList()
            : [];
        Assert.Empty(remainingFiles);

        // Editor resets demo data -> 4 cases + 3 mock PNGs restored cleanly
        var resetResp = await editor.PostAsync("/api/demo/reset", null);
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);

        var restoredDash = await editor.GetFromJsonAsync<DashboardResponseDto>("/api/dashboard", JsonOpts);
        Assert.NotNull(restoredDash);
        Assert.Equal(4, restoredDash.Cases.Count);
        Assert.Equal(3, restoredDash.ActiveCasesCount);
        Assert.Equal(2, restoredDash.UrgentDeadlinesCount);
        Assert.Equal(1, restoredDash.ClosedThisYearCount);

        var restoredFiles = Directory.EnumerateFiles(factory.EvidenceRoot, "*.png", SearchOption.AllDirectories).ToList();
        Assert.Equal(3, restoredFiles.Count);
    }

    [Fact]
    public async Task SingleProcessHost_ServesSpaIndexAndDashboardApiTogether()
    {
        var tempWebRoot = Path.Combine(Path.GetTempPath(), $"jiumi-prod-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempWebRoot);
        await File.WriteAllTextAsync(
            Path.Combine(tempWebRoot, "index.html"),
            "<!doctype html><html><body><div id=\"root\">JiuMi-CaseBoard</div></body></html>");

        try
        {
            using var baseFactory = new CaseBoardTestFactory(new Dictionary<string, string?>
            {
                ["DemoSeed:AutoSeedOnEmpty"] = "true"
            });
            using var factory = baseFactory.WithWebHostBuilder(b => b.UseWebRoot(tempWebRoot));
            using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
            {
                HandleCookies = true
            });

            var spaResp = await client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, spaResp.StatusCode);
            Assert.Contains("JiuMi-CaseBoard", await spaResp.Content.ReadAsStringAsync());

            var loginResp = await client.PostAsJsonAsync("/api/auth/login", new { username = "viewer", password = "viewer123" });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            var dashResp = await client.GetAsync("/api/dashboard");
            Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);
            var dash = await dashResp.Content.ReadFromJsonAsync<DashboardResponseDto>(JsonOpts);
            Assert.NotNull(dash);
            Assert.Equal(4, dash.Cases.Count);
        }
        finally
        {
            Directory.Delete(tempWebRoot, recursive: true);
        }
    }

    private sealed record DashboardResponseDto(
        int ActiveCasesCount,
        int UrgentDeadlinesCount,
        int ClosedThisYearCount,
        decimal TotalActiveEstimatedSeverance,
        List<StageCountDto> StageDistribution,
        List<DashboardCaseDto> Cases);

    private sealed record StageCountDto(CaseStage Stage, int Count);

    private sealed record DashboardCaseDto(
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
}
