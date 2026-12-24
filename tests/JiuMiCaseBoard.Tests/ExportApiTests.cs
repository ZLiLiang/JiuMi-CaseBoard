using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SkiaSharp;

namespace JiuMiCaseBoard.Tests;

public class ExportApiTests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private sealed class DeterministicExportOcrEngine : IOcrEngine
    {
        public Task<OcrEngineResult> RecognizeAsync(string imagePath, CancellationToken ct = default)
        {
            var fileName = Path.GetFileName(imagePath);
            var tag = fileName.Contains("shot2", StringComparison.OrdinalIgnoreCase) ? "第二张" : "第一张";
            var blocks = new List<OcrTextBlock>
            {
                Block("2026年3月15日 10:20", 330, 120, 670, 160),
                Block($"员工沟通记录-{tag}：请确认N+1方案", 120, 240, 620, 320),
                Block($"HR回复-{tag}：已核算并附说明", 400, 420, 880, 500),
                Block("误识别噪点行", 120, 580, 360, 620)
            };

            return Task.FromResult(new OcrEngineResult(1000, 1400, blocks));
        }

        private static OcrTextBlock Block(string text, int x1, int y1, int x2, int y2) =>
            new(text,
                [new OcrPoint(x1, y1), new OcrPoint(x2, y1), new OcrPoint(x2, y2), new OcrPoint(x1, y2)],
                0.96f);
    }

    private static byte[] CreateValidPngBytes(int width = 400, int height = 560, SKColor? bg = null)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(bg ?? new SKColor(0xF5, 0xF5, 0xF5));
        using var paint = new SKPaint { Color = new SKColor(0x95, 0xEC, 0x69), IsAntialias = true };
        canvas.DrawRoundRect(new SKRect(140, 160, 360, 220), 10, 10, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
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

    private static async Task<CasePayload> CreateCaseAsync(HttpClient editor, string employeeName = "张伟（演示）")
    {
        var resp = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName,
            employeeCode = "EMP-601",
            tenureYears = 4.5m,
            department = "产品研发部",
            category = "MutualSeparation",
            stage = "Negotiation",
            keyDeadline = "2026-12-30",
            summary = "协商解除劳动合同沟通记录与补偿方案确认。"
        });
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var payload = await resp.Content.ReadFromJsonAsync<CasePayload>(JsonOpts);
        Assert.NotNull(payload);
        return payload!;
    }

    private static async Task<List<EvidencePayload>> UploadFilesAsync(
        HttpClient editor,
        int caseId,
        bool isChatScreenshot,
        params (string FileName, byte[] Bytes)[] files)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (fileName, bytes) in files)
        {
            form.Add(new ByteArrayContent(bytes), "files", fileName);
        }
        form.Add(new StringContent(isChatScreenshot ? "true" : "false"), "isChatScreenshot");

        var resp = await editor.PostAsync($"/api/cases/{caseId}/evidence", form);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        var items = await resp.Content.ReadFromJsonAsync<List<EvidencePayload>>(JsonOpts);
        Assert.NotNull(items);
        return items!;
    }

    private static async Task<WorkbenchPayload> WaitUntilAllOcrCompletedAsync(HttpClient client, int caseId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var resp = await client.GetAsync($"/api/cases/{caseId}/ocr/workbench");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var wb = await resp.Content.ReadFromJsonAsync<WorkbenchPayload>(JsonOpts);
            if (wb is not null && wb.Screenshots.Count > 0 && wb.Screenshots.All(s => s.OcrStatus == "Completed"))
            {
                return wb;
            }
            await Task.Delay(50);
        }
        throw new TimeoutException("Timed out waiting for OCR completion.");
    }

    [Fact]
    public async Task OcrPdfExport_ReturnsValidPdf_ForZhAndEn_AndBothRoles_AndHandlesEmptyScreenshots()
    {
        var stubOcr = new DeterministicExportOcrEngine();
        using var factory = new CaseBoardTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOcrEngine>();
            services.AddSingleton<IOcrEngine>(stubOcr);
        });

        using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var created = await CreateCaseAsync(editor);

        // Unauthenticated should be 401
        var unauthResp = await anon.GetAsync($"/api/cases/{created.Id}/exports/ocr-pdf?lang=zh");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        // Empty screenshots case still produces a valid PDF
        var emptyPdfResp = await viewer.GetAsync($"/api/cases/{created.Id}/exports/ocr-pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, emptyPdfResp.StatusCode);
        Assert.Equal("application/pdf", emptyPdfResp.Content.Headers.ContentType?.MediaType);
        var emptyPdfBytes = await emptyPdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(emptyPdfBytes.Length > 500, "Empty-case PDF should still be a valid non-empty document");
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(emptyPdfBytes, 0, 5));

        // Upload real PNG screenshots and wait for OCR
        await UploadFilesAsync(editor, created.Id, true,
            ("shot1.png", CreateValidPngBytes(400, 560, new SKColor(0xF5, 0xF5, 0xF5))),
            ("shot2.png", CreateValidPngBytes(400, 560, new SKColor(0xEE, 0xF2, 0xF5))));
        await WaitUntilAllOcrCompletedAsync(editor, created.Id);

        // Editor exports zh PDF
        var zhResp = await editor.GetAsync($"/api/cases/{created.Id}/exports/ocr-pdf?lang=zh");
        Assert.Equal(HttpStatusCode.OK, zhResp.StatusCode);
        Assert.Equal("application/pdf", zhResp.Content.Headers.ContentType?.MediaType);
        var zhBytes = await zhResp.Content.ReadAsByteArrayAsync();
        Assert.True(zhBytes.Length > 2000);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(zhBytes, 0, 5));

        // Viewer exports en PDF
        var enResp = await viewer.GetAsync($"/api/cases/{created.Id}/exports/ocr-pdf?lang=en");
        Assert.Equal(HttpStatusCode.OK, enResp.StatusCode);
        Assert.Equal("application/pdf", enResp.Content.Headers.ContentType?.MediaType);
        var enBytes = await enResp.Content.ReadAsByteArrayAsync();
        Assert.True(enBytes.Length > 2000);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(enBytes, 0, 5));

        // Non-existent case returns 404
        var notFound = await viewer.GetAsync("/api/cases/999999/exports/ocr-pdf?lang=zh");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task OcrDocxExport_ReturnsValidOpenXml_RespectsSortOrder_Edits_Deletes_AndBilingualHeaders()
    {
        var stubOcr = new DeterministicExportOcrEngine();
        using var factory = new CaseBoardTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOcrEngine>();
            services.AddSingleton<IOcrEngine>(stubOcr);
        });

        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var created = await CreateCaseAsync(editor);
        await UploadFilesAsync(editor, created.Id, true,
            ("shot1.png", CreateValidPngBytes()),
            ("shot2.png", CreateValidPngBytes()));

        var wb = await WaitUntilAllOcrCompletedAsync(editor, created.Id);
        var shot1 = wb.Screenshots.Single(s => s.OriginalFileName == "shot1.png");
        var shot2 = wb.Screenshots.Single(s => s.OriginalFileName == "shot2.png");

        // Reorder so shot2 comes first
        var reorderResp = await editor.PutAsJsonAsync($"/api/cases/{created.Id}/ocr/screenshots/reorder", new
        {
            evidenceFileIds = new[] { shot2.Id, shot1.Id }
        });
        Assert.Equal(HttpStatusCode.OK, reorderResp.StatusCode);

        // Edit one message and delete noise messages
        var toEdit = wb.Messages.First(m => m.EvidenceFileId == shot2.Id && m.TextContent.Contains("员工沟通记录"));
        var editResp = await editor.PutAsJsonAsync($"/api/cases/{created.Id}/ocr/messages/{toEdit.Id}", new
        {
            textContent = "人工修正后的赔偿确认记录",
            speakerRole = "Employee",
            messageTimeText = "10:25"
        });
        Assert.Equal(HttpStatusCode.OK, editResp.StatusCode);

        foreach (var noise in wb.Messages.Where(m => m.TextContent.Contains("误识别噪点行")))
        {
            var delResp = await editor.DeleteAsync($"/api/cases/{created.Id}/ocr/messages/{noise.Id}");
            Assert.Equal(HttpStatusCode.OK, delResp.StatusCode);
        }

        // Editor exports zh docx
        var zhResp = await editor.GetAsync($"/api/cases/{created.Id}/exports/ocr-docx?lang=zh");
        Assert.Equal(HttpStatusCode.OK, zhResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", zhResp.Content.Headers.ContentType?.MediaType);
        var zhText = ExtractDocxText(await zhResp.Content.ReadAsByteArrayAsync());

        Assert.Contains("聊天记录结构化文字纪要", zhText);
        Assert.Contains("案号", zhText);
        Assert.Contains(created.CaseNo, zhText);
        Assert.Contains("人工修正后的赔偿确认记录", zhText);
        Assert.DoesNotContain("误识别噪点行", zhText);
        Assert.True(zhText.IndexOf("shot2.png", StringComparison.Ordinal) < zhText.IndexOf("shot1.png", StringComparison.Ordinal),
            "shot2.png should appear before shot1.png after reordering.");

        // Viewer exports en docx
        var enResp = await viewer.GetAsync($"/api/cases/{created.Id}/exports/ocr-docx?lang=en");
        Assert.Equal(HttpStatusCode.OK, enResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", enResp.Content.Headers.ContentType?.MediaType);
        var enText = ExtractDocxText(await enResp.Content.ReadAsByteArrayAsync());

        Assert.Contains("Structured Chat Transcript", enText);
        Assert.Contains("Case No", enText);
        Assert.Contains("人工修正后的赔偿确认记录", enText);
        Assert.DoesNotContain("误识别噪点行", enText);
    }

    [Fact]
    public async Task FullCaseZipBundleAndSummaryPdf_ProducesExactLayout_ValidSha256Sums_BilingualSummary_AndDoesNotPolluteEvidenceDir()
    {
        var stubOcr = new DeterministicExportOcrEngine();
        using var factory = new CaseBoardTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOcrEngine>();
            services.AddSingleton<IOcrEngine>(stubOcr);
        });

        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var created = await CreateCaseAsync(editor, "李明（演示）");

        // Upload general evidence (including duplicate filename + one to archive)
        var generalUploaded = await UploadFilesAsync(editor, created.Id, false,
            ("notice.pdf", Encoding.UTF8.GetBytes("%PDF-1.4\nfirst-notice-content")),
            ("notice.pdf", Encoding.UTF8.GetBytes("%PDF-1.4\nsecond-notice-content")),
            ("archived_old.pdf", Encoding.UTF8.GetBytes("%PDF-1.4\narchived-file")));

        var toArchive = generalUploaded.Single(e => e.OriginalFileName == "archived_old.pdf");
        var archiveResp = await editor.DeleteAsync($"/api/cases/{created.Id}/evidence/{toArchive.Id}");
        Assert.Equal(HttpStatusCode.OK, archiveResp.StatusCode);

        // Upload chat screenshot and wait for OCR
        await UploadFilesAsync(editor, created.Id, true, ("chat_01.png", CreateValidPngBytes()));
        await WaitUntilAllOcrCompletedAsync(editor, created.Id);

        // Add timeline event
        var timelineResp = await editor.PostAsJsonAsync($"/api/cases/{created.Id}/timeline", new
        {
            eventDate = "2026-12-20",
            description = "首次协商面谈并送达书面说明",
            linkedEvidenceId = generalUploaded[0].Id,
            isUrgent = true
        });
        Assert.Equal(HttpStatusCode.Created, timelineResp.StatusCode);

        // Backfill severance calculation
        var backfillResp = await editor.PostAsJsonAsync($"/api/cases/{created.Id}/severance/backfill", new
        {
            monthlyWage = 20000m,
            tenureYears = 4.5m,
            mode = "NPlusOne",
            roundingRule = "StatutoryHalfYear",
            threeTimesAvgWageCap = 36000m,
            applyWageCap = true,
            applyTwelveYearCap = true,
            applyNoticePayCap = false,
            customAdjustment = 5000m,
            adjustmentNote = "协商关怀过渡金"
        });
        Assert.Equal(HttpStatusCode.OK, backfillResp.StatusCode);

        // Snapshot immutable evidence archive files BEFORE export
        var filesBefore = Directory.EnumerateFiles(factory.EvidenceRoot, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        // Editor downloads zh bundle.zip (includes localized 04_案卷摘要单.pdf and 04_案卷摘要单.md)
        var zhZipResp = await editor.GetAsync($"/api/cases/{created.Id}/exports/bundle.zip?lang=zh");
        Assert.Equal(HttpStatusCode.OK, zhZipResp.StatusCode);
        Assert.Equal("application/zip", zhZipResp.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"{created.CaseNo}_CaseBundle.zip", zhZipResp.Content.Headers.ContentDisposition?.ToString() ?? string.Empty);
        var zhZipBytes = await zhZipResp.Content.ReadAsByteArrayAsync();
        VerifyZipBundle(zhZipBytes, created.CaseNo, expectedLang: "zh");

        // Viewer downloads en bundle.zip
        var enZipResp = await viewer.GetAsync($"/api/cases/{created.Id}/exports/bundle.zip?lang=en");
        Assert.Equal(HttpStatusCode.OK, enZipResp.StatusCode);
        Assert.Equal("application/zip", enZipResp.Content.Headers.ContentType?.MediaType);
        var enZipBytes = await enZipResp.Content.ReadAsByteArrayAsync();
        VerifyZipBundle(enZipBytes, created.CaseNo, expectedLang: "en");

        // Verify immutable evidence archive directory was NOT polluted
        var filesAfter = Directory.EnumerateFiles(factory.EvidenceRoot, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(filesBefore, filesAfter);
    }

    [Fact]
    public void ChatTranscriptDocxExporter_PreservesMultiLineTextWithOpenXmlBreaks()
    {
        var exporter = new JiuMiCaseBoard.Api.Services.Exports.ChatTranscriptDocxExporter();
        var shot = new JiuMiCaseBoard.Api.Domain.Entities.EvidenceFile
        {
            Id = 1,
            OriginalFileName = "multiline.png",
            Sha256Hash = "abc123",
            IsChatScreenshot = true
        };
        var msg = new JiuMiCaseBoard.Api.Domain.Entities.ChatOcrMessage
        {
            Id = 10,
            EvidenceFileId = 1,
            SequenceNo = 1,
            SpeakerRole = JiuMiCaseBoard.Api.Domain.SpeakerRole.Employee,
            TextContent = "第一行说明\n第二行补充\r\n第三行确认"
        };
        var data = new JiuMiCaseBoard.Api.Services.Exports.CaseExportData(
            Case: new JiuMiCaseBoard.Api.Domain.Entities.CaseRecord
            {
                Id = 1,
                CaseNo = "2026-ER-999",
                EmployeeName = "测试员工"
            },
            ActiveEvidenceFiles: [shot],
            ChatScreenshots: [shot],
            MessagesByScreenshotId: new Dictionary<int, IReadOnlyList<JiuMiCaseBoard.Api.Domain.Entities.ChatOcrMessage>> { [1] = [msg] },
            TimelineEvents: []);

        var docxBytes = exporter.Generate(data, JiuMiCaseBoard.Api.Services.Exports.ExportLanguage.Zh);
        using var ms = new MemoryStream(docxBytes);
        using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        Assert.NotNull(body);
        var breaks = body!.Descendants<DocumentFormat.OpenXml.Wordprocessing.Break>().ToList();
        Assert.Equal(2, breaks.Count);
        Assert.Contains("第一行说明", body.InnerText);
        Assert.Contains("第二行补充", body.InnerText);
        Assert.Contains("第三行确认", body.InnerText);
    }

    private static void VerifyZipBundle(byte[] zipBytes, string caseNo, string expectedLang)
    {
        using var ms = new MemoryStream(zipBytes);
        using var archive = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Read);

        var entryNames = archive.Entries.Select(e => e.FullName).ToList();

        // Required derived files
        var ocrPdfEntry = archive.GetEntry("02_聊天记录OCR图文对照.pdf");
        var ocrDocxEntry = archive.GetEntry("03_聊天记录纪要.docx");
        var summaryPdfEntry = archive.GetEntry("04_案卷摘要单.pdf");
        var summaryMdEntry = archive.GetEntry("04_案卷摘要单.md");
        var shaEntry = archive.GetEntry("01_原件只读副本/SHA256SUMS.txt");

        Assert.NotNull(ocrPdfEntry);
        Assert.NotNull(ocrDocxEntry);
        Assert.NotNull(summaryPdfEntry);
        Assert.NotNull(summaryMdEntry);
        Assert.NotNull(shaEntry);

        // Valid PDFs
        var ocrPdfBytes = ReadEntryBytes(ocrPdfEntry!);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(ocrPdfBytes, 0, 5));
        var summaryPdfBytes = ReadEntryBytes(summaryPdfEntry!);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(summaryPdfBytes, 0, 5));

        // Valid OpenXML docx
        var docxText = ExtractDocxText(ReadEntryBytes(ocrDocxEntry!));
        Assert.Contains(caseNo, docxText);

        // Valid Markdown summary with fully localized headers, mode, note, and breakdown labels
        var mdText = Encoding.UTF8.GetString(ReadEntryBytes(summaryMdEntry!));
        Assert.Contains(caseNo, mdText);
        Assert.Contains("李明（演示）", mdText);
        Assert.Contains("首次协商面谈并送达书面说明", mdText);
        Assert.Contains("协商关怀过渡金", mdText);
        Assert.DoesNotContain("`statutorySeverance`", mdText);
        Assert.DoesNotContain("`noticePay`", mdText);
        Assert.DoesNotContain("`customAdjustment`", mdText);
        if (expectedLang == "zh")
        {
            Assert.Contains("员工关系案卷摘要单", mdText);
            Assert.Contains("| 字段 | 内容 |", mdText);
            Assert.Contains("**计算模式**: N+1（含代通知金）", mdText);
            Assert.Contains("**调整备注**: 协商关怀过渡金", mdText);
            Assert.Contains("法定经济补偿 / 赔偿金", mdText);
            Assert.Contains("代通知金（+1）", mdText);
            Assert.Contains("自定义调整项", mdText);
        }
        else
        {
            Assert.Contains("HR Case Summary Sheet", mdText);
            Assert.Contains("| Field | Value |", mdText);
            Assert.Contains("**Mode**: N+1 (With Notice Pay)", mdText);
            Assert.Contains("**Adjustment Note**: 协商关怀过渡金", mdText);
            Assert.Contains("Statutory Severance", mdText);
            Assert.Contains("Notice Pay (+1)", mdText);
            Assert.Contains("Custom Adjustment", mdText);
        }

        // Originals in 01_原件只读副本/ (3 active files: 2 duplicate-named notice.pdf + 1 chat_01.png; archived_old.pdf excluded)
        var originalEntries = archive.Entries
            .Where(e => e.FullName.StartsWith("01_原件只读副本/", StringComparison.Ordinal) &&
                        !e.FullName.EndsWith("/", StringComparison.Ordinal) &&
                        !e.FullName.Equals("01_原件只读副本/SHA256SUMS.txt", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(3, originalEntries.Count);
        Assert.DoesNotContain(originalEntries, e => e.FullName.Contains("archived_old.pdf", StringComparison.Ordinal));

        // Verify EVERY line in SHA256SUMS.txt matches the exact SHA-256 of the bundled original file
        var shaLines = Encoding.UTF8.GetString(ReadEntryBytes(shaEntry!))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal(originalEntries.Count, shaLines.Length);
        foreach (var line in shaLines)
        {
            var parts = line.Split("  ", 2, StringSplitOptions.None);
            Assert.Equal(2, parts.Length);
            var expectedHash = parts[0].ToLowerInvariant();
            var fileName = parts[1];

            var fileEntry = archive.GetEntry($"01_原件只读副本/{fileName}");
            Assert.NotNull(fileEntry);
            var fileBytes = ReadEntryBytes(fileEntry!);
            var actualHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fileBytes)).ToLowerInvariant();
            Assert.Equal(expectedHash, actualHash);
        }
    }

    private static byte[] ReadEntryBytes(System.IO.Compression.ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string ExtractDocxText(byte[] docxBytes)
    {
        using var ms = new MemoryStream(docxBytes);
        using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(ms, false);
        Assert.NotNull(doc.MainDocumentPart?.Document?.Body);
        return doc.MainDocumentPart!.Document!.Body!.InnerText;
    }

    private sealed record CasePayload(int Id, string CaseNo, string EmployeeName);
    private sealed record EvidencePayload(int Id, string OriginalFileName, string Sha256Hash, string OcrStatus, int SortOrder);
    private sealed record OcrMessagePayload(int Id, int EvidenceFileId, int SequenceNo, string SpeakerRole, string TextContent, bool IsHumanEdited);
    private sealed record WorkbenchPayload(int CaseId, string CaseNo, List<EvidencePayload> Screenshots, List<OcrMessagePayload> Messages);
}
