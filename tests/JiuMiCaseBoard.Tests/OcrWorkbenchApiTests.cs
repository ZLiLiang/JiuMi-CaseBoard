using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace JiuMiCaseBoard.Tests;

public class OcrWorkbenchApiTests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private static readonly byte[] FakePngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01];

    private sealed class DeterministicOcrEngine : IOcrEngine
    {
        public int CallCount { get; private set; }
        public string Suffix { get; set; } = "v1";

        public Task<OcrEngineResult> RecognizeAsync(string imagePath, CancellationToken ct = default)
        {
            CallCount++;
            var tag = Suffix;
            var blocks = new List<OcrTextBlock>
            {
                Block("2026年3月12日 14:30", 350, 260, 650, 300),
                Block($"员工消息-{tag}", 140, 380, 560, 430),
                Block($"HR回复-{tag}", 420, 520, 860, 570)
            };

            return Task.FromResult(new OcrEngineResult(1000, 2000, blocks));
        }

        private static OcrTextBlock Block(string text, int x1, int y1, int x2, int y2) =>
            new(text,
                [new OcrPoint(x1, y1), new OcrPoint(x2, y1), new OcrPoint(x2, y2), new OcrPoint(x1, y2)],
                0.96f);
    }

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

    private static async Task<int> CreateCaseAsync(HttpClient editor)
    {
        var resp = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Chen Lin",
            employeeCode = "EMP-500",
            tenureYears = 2.5m,
            department = "Operations",
            category = "MutualSeparation",
            stage = "Investigation",
            summary = "OCR workbench integration test case."
        });
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var payload = await resp.Content.ReadFromJsonAsync<CaseIdPayload>(JsonOpts);
        Assert.NotNull(payload);
        return payload!.Id;
    }

    private static async Task<List<EvidenceItemPayload>> UploadChatScreenshotsAsync(
        HttpClient editor,
        int caseId,
        params string[] fileNames)
    {
        using var form = new MultipartFormDataContent();
        foreach (var fileName in fileNames)
        {
            form.Add(new ByteArrayContent(FakePngBytes), "files", fileName);
        }
        form.Add(new StringContent("true"), "isChatScreenshot");

        var resp = await editor.PostAsync($"/api/cases/{caseId}/evidence", form);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var items = await resp.Content.ReadFromJsonAsync<List<EvidenceItemPayload>>(JsonOpts);
        Assert.NotNull(items);
        return items!;
    }

    private static async Task<WorkbenchPayload> WaitUntilAllCompletedAsync(
        HttpClient client,
        int caseId,
        TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        WorkbenchPayload? latest = null;

        while (DateTime.UtcNow < deadline)
        {
            var resp = await client.GetAsync($"/api/cases/{caseId}/ocr/workbench");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            latest = await resp.Content.ReadFromJsonAsync<WorkbenchPayload>(JsonOpts);
            if (latest is not null &&
                latest.Screenshots.Count > 0 &&
                latest.Screenshots.All(s => s.OcrStatus == "Completed"))
            {
                return latest;
            }
            await Task.Delay(50);
        }

        Assert.Fail($"Timed out waiting for OCR completion. Last statuses: {string.Join(", ", latest?.Screenshots.Select(s => s.OcrStatus) ?? [])}");
        return latest!;
    }

    [Fact]
    public async Task AsyncOcrPipeline_Reorder_EditLocks_Rerun_ManualAddDelete_AndViewer403()
    {
        var fakeEngine = new DeterministicOcrEngine();
        using var factory = new CaseBoardTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOcrEngine>();
            services.AddSingleton<IOcrEngine>(fakeEngine);
        });

        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var caseId = await CreateCaseAsync(editor);

        // 1. Upload 2 chat screenshots -> enqueued asynchronously, completes via background worker
        var uploaded = await UploadChatScreenshotsAsync(editor, caseId, "chat_a.png", "chat_b.png");
        Assert.Equal(2, uploaded.Count);
        Assert.All(uploaded, u => Assert.Equal("Pending", u.OcrStatus));

        var workbench = await WaitUntilAllCompletedAsync(editor, caseId);
        Assert.Equal(2, workbench.Screenshots.Count);
        Assert.Equal(6, workbench.Messages.Count); // 3 clustered messages per screenshot
        Assert.Equal(uploaded[0].Id, workbench.Screenshots[0].Id);
        Assert.Equal(uploaded[1].Id, workbench.Screenshots[1].Id);

        // 2. Reorder screenshots -> second screenshot moves first, message stream reflects new order
        var reorderResp = await editor.PutAsJsonAsync($"/api/cases/{caseId}/ocr/screenshots/reorder", new
        {
            evidenceFileIds = new[] { uploaded[1].Id, uploaded[0].Id }
        });
        Assert.Equal(HttpStatusCode.OK, reorderResp.StatusCode);

        var afterReorder = await editor.GetFromJsonAsync<WorkbenchPayload>($"/api/cases/{caseId}/ocr/workbench", JsonOpts);
        Assert.NotNull(afterReorder);
        Assert.Equal(uploaded[1].Id, afterReorder!.Screenshots[0].Id);
        Assert.Equal(uploaded[0].Id, afterReorder.Screenshots[1].Id);
        Assert.Equal(uploaded[1].Id, afterReorder.Messages[0].EvidenceFileId);

        // 3. Edit a message on shot A -> sets IsHumanEdited = true
        var shotAId = uploaded[0].Id;
        var shotAMessages = afterReorder.Messages.Where(m => m.EvidenceFileId == shotAId).ToList();
        var employeeMsg = shotAMessages.Single(m => m.SpeakerRole == "Employee");
        var hrMsg = shotAMessages.Single(m => m.SpeakerRole == "HR");

        var editResp = await editor.PutAsJsonAsync($"/api/cases/{caseId}/ocr/messages/{employeeMsg.Id}", new
        {
            textContent = "人工校对后的员工发言",
            speakerRole = "HR",
            messageTimeText = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, editResp.StatusCode);
        var editedDto = await editResp.Content.ReadFromJsonAsync<OcrMessagePayload>(JsonOpts);
        Assert.NotNull(editedDto);
        Assert.True(editedDto!.IsHumanEdited);
        Assert.Equal("人工校对后的员工发言", editedDto.TextContent);
        Assert.Equal("HR", editedDto.SpeakerRole);

        // 4. Soft-delete HR message on shot A (locks deletion so normal rerun won't resurrect)
        var delResp = await editor.DeleteAsync($"/api/cases/{caseId}/ocr/messages/{hrMsg.Id}");
        Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);

        // 5. Manually add a missed message on shot A
        var addResp = await editor.PostAsJsonAsync($"/api/cases/{caseId}/ocr/messages", new
        {
            evidenceFileId = shotAId,
            speakerRole = "Employee",
            textContent = "人工补录的遗漏聊天内容",
            messageTimeText = (string?)null
        });
        Assert.Equal(HttpStatusCode.Created, addResp.StatusCode);
        var addedDto = await addResp.Content.ReadFromJsonAsync<OcrMessagePayload>(JsonOpts);
        Assert.NotNull(addedDto);
        Assert.True(addedDto!.IsHumanEdited);

        // 6. Normal re-run (forceOverwrite = false) with new OCR output "v2":
        //    - Unedited Timestamp updates to v1/v2
        //    - Human-edited message stays locked ("人工校对后的员工发言")
        //    - Human-deleted message stays deleted
        //    - Manually added message stays preserved
        fakeEngine.Suffix = "v2";
        var rerunResp = await editor.PostAsJsonAsync($"/api/cases/{caseId}/ocr/screenshots/{shotAId}/rerun", new
        {
            forceOverwrite = false
        });
        Assert.Equal(HttpStatusCode.Accepted, rerunResp.StatusCode);

        var afterNormalRerun = await WaitUntilAllCompletedAsync(editor, caseId);
        var shotAAfterNormal = afterNormalRerun.Messages.Where(m => m.EvidenceFileId == shotAId).ToList();
        Assert.Contains(shotAAfterNormal, m => m.TextContent == "人工校对后的员工发言" && m.IsHumanEdited);
        Assert.Contains(shotAAfterNormal, m => m.TextContent == "人工补录的遗漏聊天内容" && m.IsHumanEdited);
        Assert.DoesNotContain(shotAAfterNormal, m => m.TextContent.Contains("HR回复-v2"));
        Assert.DoesNotContain(shotAAfterNormal, m => m.TextContent.Contains("员工消息-v2"));

        // 7. Force-overwrite re-run (forceOverwrite = true) replaces ALL messages including locked ones
        fakeEngine.Suffix = "v3";
        var forceRerunResp = await editor.PostAsJsonAsync($"/api/cases/{caseId}/ocr/screenshots/{shotAId}/rerun", new
        {
            forceOverwrite = true
        });
        Assert.Equal(HttpStatusCode.Accepted, forceRerunResp.StatusCode);

        var afterForceRerun = await WaitUntilAllCompletedAsync(editor, caseId);
        var shotAAfterForce = afterForceRerun.Messages.Where(m => m.EvidenceFileId == shotAId).ToList();
        Assert.Equal(3, shotAAfterForce.Count);
        Assert.All(shotAAfterForce, m => Assert.False(m.IsHumanEdited));
        Assert.Contains(shotAAfterForce, m => m.TextContent == "员工消息-v3");
        Assert.Contains(shotAAfterForce, m => m.TextContent == "HR回复-v3");

        // 8. Viewer can read workbench, but receives 403 Forbidden on every write endpoint
        var viewerGet = await viewer.GetAsync($"/api/cases/{caseId}/ocr/workbench");
        Assert.Equal(HttpStatusCode.OK, viewerGet.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync(
            $"/api/cases/{caseId}/ocr/screenshots/reorder",
            new { evidenceFileIds = new[] { shotAId } })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(
            $"/api/cases/{caseId}/ocr/screenshots/{shotAId}/rerun",
            new { forceOverwrite = false })).StatusCode);

        var targetMsgId = shotAAfterForce[0].Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync(
            $"/api/cases/{caseId}/ocr/messages/{targetMsgId}",
            new { textContent = "hack", speakerRole = "HR" })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync(
            $"/api/cases/{caseId}/ocr/messages/{targetMsgId}")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync(
            $"/api/cases/{caseId}/ocr/messages",
            new { evidenceFileId = shotAId, speakerRole = "HR", textContent = "hack" })).StatusCode);
    }

    [Fact]
    public async Task ManualInsert_FollowedByNonForcedRerun_PreservesManualAndAllUneditedOcrMessages()
    {
        var fakeEngine = new DeterministicOcrEngine();
        using var factory = new CaseBoardTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOcrEngine>();
            services.AddSingleton<IOcrEngine>(fakeEngine);
        });

        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");

        var caseId = await CreateCaseAsync(editor);

        var uploaded = await UploadChatScreenshotsAsync(editor, caseId, "shot_insert.png");
        var shotId = uploaded[0].Id;

        var initial = await WaitUntilAllCompletedAsync(editor, caseId);
        Assert.Equal(3, initial.Messages.Count); // seq 1 (Timestamp), seq 2 (Employee), seq 3 (HR)

        // Insert a manual message AFTER sequence 1 (shifts OCR #2 -> seq 3, OCR #3 -> seq 4)
        var insertResp = await editor.PostAsJsonAsync($"/api/cases/{caseId}/ocr/messages", new
        {
            evidenceFileId = shotId,
            speakerRole = "Employee",
            textContent = "中间手动补录消息",
            messageTimeText = (string?)null,
            insertAfterSequenceNo = 1
        });
        Assert.Equal(HttpStatusCode.Created, insertResp.StatusCode);

        // Non-forced re-run with updated OCR text "v2"
        fakeEngine.Suffix = "v2";
        var rerunResp = await editor.PostAsJsonAsync($"/api/cases/{caseId}/ocr/screenshots/{shotId}/rerun", new
        {
            forceOverwrite = false
        });
        Assert.Equal(HttpStatusCode.Accepted, rerunResp.StatusCode);

        var afterRerun = await WaitUntilAllCompletedAsync(editor, caseId);
        var msgs = afterRerun.Messages.Where(m => m.EvidenceFileId == shotId).OrderBy(m => m.SequenceNo).ToList();

        // All 4 messages must be intact: 3 updated OCR messages + 1 manual message at slot 2
        Assert.Equal(4, msgs.Count);
        Assert.Equal(new[] { 1, 2, 3, 4 }, msgs.Select(m => m.SequenceNo).ToArray());
        Assert.Equal("Timestamp", msgs[0].SpeakerRole);
        Assert.Equal("中间手动补录消息", msgs[1].TextContent);
        Assert.True(msgs[1].IsHumanEdited);
        Assert.Equal("员工消息-v2", msgs[2].TextContent);
        Assert.False(msgs[2].IsHumanEdited);
        Assert.Equal("HR回复-v2", msgs[3].TextContent);
        Assert.False(msgs[3].IsHumanEdited);
    }

    private sealed record CaseIdPayload(int Id);

    private sealed record EvidenceItemPayload(int Id, string OriginalFileName, string OcrStatus, int SortOrder);

    private sealed record OcrMessagePayload(
        int Id,
        int CaseId,
        int EvidenceFileId,
        int SequenceNo,
        string SpeakerRole,
        string? MessageTimeText,
        string TextContent,
        double Confidence,
        string BboxJson,
        bool IsHumanEdited);

    private sealed record WorkbenchPayload(
        int CaseId,
        string CaseNo,
        string EmployeeName,
        List<EvidenceItemPayload> Screenshots,
        List<OcrMessagePayload> Messages);
}
