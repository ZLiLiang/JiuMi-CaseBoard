using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JiuMiCaseBoard.Tests;

public class CaseWorkspaceTests
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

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
    public async Task Editor_CreatesSequentialCases_SwitchesStages_UpdatesMetadata_AndViewerIsReadOnly()
    {
        using var factory = new CaseBoardTestFactory();
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var year = DateTime.UtcNow.Year;

        // Create first case
        var createResp1 = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Zhang Wei",
            employeeCode = "EMP-001",
            tenureYears = 3.5m,
            department = "R&D",
            category = "MutualSeparation",
            stage = "Intake",
            keyDeadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(5)).ToString("yyyy-MM-dd"),
            summary = "Initial mutual separation discussion."
        });

        Assert.Equal(HttpStatusCode.Created, createResp1.StatusCode);
        var case1 = await createResp1.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(case1);
        Assert.Equal($"{year}-ER-001", case1.CaseNo);
        Assert.Equal("Zhang Wei", case1.EmployeeName);
        Assert.Equal("Intake", case1.Stage);
        Assert.Equal("MutualSeparation", case1.Category);

        // Create second case -> sequential case number
        var createResp2 = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Li Na",
            employeeCode = "EMP-002",
            tenureYears = 1.2m,
            department = "Sales",
            category = "PerformanceDispute",
            stage = "Investigation",
            keyDeadline = (string?)null,
            summary = "PIP review follow-up."
        });

        Assert.Equal(HttpStatusCode.Created, createResp2.StatusCode);
        var case2 = await createResp2.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(case2);
        Assert.Equal($"{year}-ER-002", case2.CaseNo);

        // List cases
        var listResp = await viewer.GetAsync("/api/cases");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var cases = await listResp.Content.ReadFromJsonAsync<List<CaseSummaryPayload>>(JsonOpts);
        Assert.NotNull(cases);
        Assert.Equal(2, cases.Count);

        // Viewer can read case detail
        var viewerDetailResp = await viewer.GetAsync($"/api/cases/{case1.Id}");
        Assert.Equal(HttpStatusCode.OK, viewerDetailResp.StatusCode);

        // Editor switches stage through all 5 stages
        foreach (var nextStage in new[] { "Investigation", "Negotiation", "Arbitration", "Closed" })
        {
            var patchResp = await editor.PatchAsJsonAsync($"/api/cases/{case1.Id}/stage", new { stage = nextStage });
            Assert.Equal(HttpStatusCode.OK, patchResp.StatusCode);
            var updated = await patchResp.Content.ReadFromJsonAsync<CaseSummaryPayload>(JsonOpts);
            Assert.Equal(nextStage, updated?.Stage);
        }

        // Editor updates metadata
        var putResp = await editor.PutAsJsonAsync($"/api/cases/{case1.Id}", new
        {
            employeeName = "Zhang Wei (Updated)",
            employeeCode = "EMP-001A",
            tenureYears = 4.0m,
            department = "Engineering",
            category = "LaborArbitration",
            stage = "Arbitration",
            keyDeadline = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)).ToString("yyyy-MM-dd"),
            summary = "Updated summary."
        });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        var updatedCase = await putResp.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.Equal("Zhang Wei (Updated)", updatedCase?.EmployeeName);
        Assert.Equal("Arbitration", updatedCase?.Stage);
        Assert.Equal("LaborArbitration", updatedCase?.Category);

        // Viewer write operations return 403 Forbidden
        var viewerPost = await viewer.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Blocked",
            employeeCode = "EMP-999",
            tenureYears = 1m,
            department = "Ops",
            category = "Other",
            stage = "Intake",
            summary = "Should fail"
        });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPost.StatusCode);

        var viewerPatch = await viewer.PatchAsJsonAsync($"/api/cases/{case1.Id}/stage", new { stage = "Closed" });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPatch.StatusCode);

        var viewerPut = await viewer.PutAsJsonAsync($"/api/cases/{case1.Id}", new
        {
            employeeName = "Blocked",
            employeeCode = "EMP-001",
            tenureYears = 1m,
            department = "Ops",
            category = "Other",
            stage = "Closed",
            summary = "Blocked"
        });
        Assert.Equal(HttpStatusCode.Forbidden, viewerPut.StatusCode);
    }

    [Fact]
    public async Task Evidence_UploadImmutable_Sha256_PreviewDownload_SoftArchive_AndViewerReadOnly()
    {
        using var factory = new CaseBoardTestFactory();
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        var createResp = await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Wang Fang",
            employeeCode = "EMP-010",
            tenureYears = 2.0m,
            department = "Product",
            category = "DisciplinaryInvestigation",
            stage = "Investigation",
            summary = "Evidence archive test."
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(created);

        // 1. Upload PDF + DOCX as general evidence
        var pdfBytes = "%PDF-1.4\n1 0 obj\n<<>>\nendobj\n%%EOF"u8.ToArray();
        var docxBytes = "PK\x03\x04fake-docx-payload-for-hash-test"u8.ToArray();
        var expectedPdfHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdfBytes)).ToLowerInvariant();
        var expectedDocxHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(docxBytes)).ToLowerInvariant();

        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(pdfBytes), "files", "notice.pdf");
            form.Add(new ByteArrayContent(docxBytes), "files", "memo.docx");
            form.Add(new StringContent("false"), "isChatScreenshot");

            var uploadResp = await editor.PostAsync($"/api/cases/{created.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.Created, uploadResp.StatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<List<EvidencePayload>>(JsonOpts);
            Assert.NotNull(uploaded);
            Assert.Equal(2, uploaded.Count);

            var pdf = uploaded.Single(e => e.OriginalFileName == "notice.pdf");
            Assert.Equal(expectedPdfHash, pdf.Sha256Hash);
            Assert.Equal(pdfBytes.Length, pdf.FileSize);
            Assert.Equal("application/pdf", pdf.ContentType);
            Assert.False(pdf.IsChatScreenshot);
            Assert.Equal("None", pdf.OcrStatus);

            var docx = uploaded.Single(e => e.OriginalFileName == "memo.docx");
            Assert.Equal(expectedDocxHash, docx.Sha256Hash);
            Assert.Equal("None", docx.OcrStatus);

            // Physical file exists on disk under per-case directory and is read-only
            var diskPath = Path.Combine(factory.EvidenceRoot, pdf.StorageRelativePath);
            Assert.True(File.Exists(diskPath));
            Assert.True(File.GetAttributes(diskPath).HasFlag(FileAttributes.ReadOnly));

            // Viewer can preview (inline) and download (attachment)
            var contentResp = await viewer.GetAsync($"/api/cases/{created.Id}/evidence/{pdf.Id}/content");
            Assert.Equal(HttpStatusCode.OK, contentResp.StatusCode);
            Assert.Equal("application/pdf", contentResp.Content.Headers.ContentType?.MediaType);
            Assert.Equal("inline", contentResp.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal(pdfBytes, await contentResp.Content.ReadAsByteArrayAsync());

            var downloadResp = await viewer.GetAsync($"/api/cases/{created.Id}/evidence/{pdf.Id}/download");
            Assert.Equal(HttpStatusCode.OK, downloadResp.StatusCode);
            Assert.Equal("attachment", downloadResp.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal(pdfBytes, await downloadResp.Content.ReadAsByteArrayAsync());

            // Viewer cannot archive or upload
            var viewerDelete = await viewer.DeleteAsync($"/api/cases/{created.Id}/evidence/{pdf.Id}");
            Assert.Equal(HttpStatusCode.Forbidden, viewerDelete.StatusCode);

            // Editor soft-archives PDF -> removed from active list, disk file untouched!
            var archiveResp = await editor.DeleteAsync($"/api/cases/{created.Id}/evidence/{pdf.Id}");
            Assert.Equal(HttpStatusCode.OK, archiveResp.StatusCode);

            var activeList = await viewer.GetFromJsonAsync<List<EvidencePayload>>($"/api/cases/{created.Id}/evidence", JsonOpts);
            Assert.NotNull(activeList);
            Assert.DoesNotContain(activeList, e => e.Id == pdf.Id);

            // Physical file on disk is STILL present and byte-identical
            Assert.True(File.Exists(diskPath));
            var diskBytes = await File.ReadAllBytesAsync(diskPath);
            Assert.Equal(expectedPdfHash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(diskBytes)).ToLowerInvariant());
        }

        // 2. Upload PNG with isChatScreenshot = true -> OcrStatus = Pending
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01 };
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(pngBytes), "files", "chat_01.png");
            form.Add(new StringContent("true"), "isChatScreenshot");

            var uploadResp = await editor.PostAsync($"/api/cases/{created.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.Created, uploadResp.StatusCode);
            var uploaded = await uploadResp.Content.ReadFromJsonAsync<List<EvidencePayload>>(JsonOpts);
            Assert.NotNull(uploaded);
            var shot = Assert.Single(uploaded);
            Assert.True(shot.IsChatScreenshot);
            Assert.Equal("Pending", shot.OcrStatus);
            Assert.Equal("image/png", shot.ContentType);
        }

        // 3. Unsupported file extension -> 400 BadRequest
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent("echo hi"u8.ToArray()), "files", "script.exe");
            var badResp = await editor.PostAsync($"/api/cases/{created.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
        }

        // 4. Viewer upload -> 403 Forbidden
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent(pngBytes), "files", "viewer_blocked.png");
            var viewerUpload = await viewer.PostAsync($"/api/cases/{created.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.Forbidden, viewerUpload.StatusCode);
        }
    }

    [Fact]
    public async Task Timeline_Crud_EvidenceLinkage_ChronologicalOrder_AndViewerReadOnly()
    {
        using var factory = new CaseBoardTestFactory();
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");
        using var viewer = await CreateAuthenticatedClientAsync(factory, "viewer", "viewer123");

        // Create two cases
        var c1 = await (await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Chen Ming",
            employeeCode = "EMP-020",
            tenureYears = 5.0m,
            department = "Finance",
            category = "Negotiation".Equals("Negotiation") ? "MutualSeparation" : "Other",
            stage = "Negotiation",
            summary = "Timeline test case 1."
        })).Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(c1);

        var c2 = await (await editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = "Liu Yang",
            employeeCode = "EMP-021",
            tenureYears = 1.0m,
            department = "Finance",
            category = "Other",
            stage = "Intake",
            summary = "Timeline test case 2."
        })).Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
        Assert.NotNull(c2);

        // Upload evidence to c1 and c2
        EvidencePayload ev1;
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()), "files", "meeting_minutes.pdf");
            var resp = await editor.PostAsync($"/api/cases/{c1.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            ev1 = (await resp.Content.ReadFromJsonAsync<List<EvidencePayload>>(JsonOpts))!.Single();
        }

        EvidencePayload ev2;
        using (var form = new MultipartFormDataContent())
        {
            form.Add(new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()), "files", "other_case.pdf");
            var resp = await editor.PostAsync($"/api/cases/{c2.Id}/evidence", form);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            ev2 = (await resp.Content.ReadFromJsonAsync<List<EvidencePayload>>(JsonOpts))!.Single();
        }

        // Cross-case linkedEvidenceId -> 400 BadRequest
        var badLinkResp = await editor.PostAsJsonAsync($"/api/cases/{c1.Id}/timeline", new
        {
            eventDate = "2026-12-10",
            description = "Invalid cross-case evidence link",
            linkedEvidenceId = ev2.Id,
            isUrgent = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, badLinkResp.StatusCode);

        // Add two timeline events out of chronological order
        var addLaterResp = await editor.PostAsJsonAsync($"/api/cases/{c1.Id}/timeline", new
        {
            eventDate = "2026-12-20",
            description = "Second negotiation meeting",
            linkedEvidenceId = ev1.Id,
            isUrgent = true
        });
        Assert.Equal(HttpStatusCode.Created, addLaterResp.StatusCode);
        var laterEvent = await addLaterResp.Content.ReadFromJsonAsync<TimelinePayload>(JsonOpts);
        Assert.NotNull(laterEvent);
        Assert.Equal(ev1.Id, laterEvent.LinkedEvidenceId);
        Assert.Equal("meeting_minutes.pdf", laterEvent.LinkedEvidenceFileName);
        Assert.True(laterEvent.IsUrgent);

        var addEarlierResp = await editor.PostAsJsonAsync($"/api/cases/{c1.Id}/timeline", new
        {
            eventDate = "2026-12-05",
            description = "Initial intake call",
            linkedEvidenceId = (int?)null,
            isUrgent = false
        });
        Assert.Equal(HttpStatusCode.Created, addEarlierResp.StatusCode);
        var earlierEvent = await addEarlierResp.Content.ReadFromJsonAsync<TimelinePayload>(JsonOpts);
        Assert.NotNull(earlierEvent);

        // Viewer reads timeline -> chronologically ordered
        var timeline = await viewer.GetFromJsonAsync<List<TimelinePayload>>($"/api/cases/{c1.Id}/timeline", JsonOpts);
        Assert.NotNull(timeline);
        Assert.Equal(2, timeline.Count);
        Assert.Equal("2026-12-05", timeline[0].EventDate);
        Assert.Equal("2026-12-20", timeline[1].EventDate);

        // Editor updates earlier event
        var putResp = await editor.PutAsJsonAsync($"/api/cases/{c1.Id}/timeline/{earlierEvent.Id}", new
        {
            eventDate = "2026-12-06",
            description = "Updated intake call",
            linkedEvidenceId = ev1.Id,
            isUrgent = true
        });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
        var updatedEvent = await putResp.Content.ReadFromJsonAsync<TimelinePayload>(JsonOpts);
        Assert.Equal("Updated intake call", updatedEvent?.Description);
        Assert.Equal(ev1.Id, updatedEvent?.LinkedEvidenceId);
        Assert.True(updatedEvent?.IsUrgent);

        // Viewer write operations return 403
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/cases/{c1.Id}/timeline", new
        {
            eventDate = "2026-12-21",
            description = "Blocked",
            isUrgent = false
        })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PutAsJsonAsync($"/api/cases/{c1.Id}/timeline/{laterEvent.Id}", new
        {
            eventDate = "2026-12-21",
            description = "Blocked",
            isUrgent = false
        })).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync($"/api/cases/{c1.Id}/timeline/{laterEvent.Id}")).StatusCode);

        // Editor deletes later event
        var delResp = await editor.DeleteAsync($"/api/cases/{c1.Id}/timeline/{laterEvent.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

        var afterDelete = await viewer.GetFromJsonAsync<List<TimelinePayload>>($"/api/cases/{c1.Id}/timeline", JsonOpts);
        Assert.NotNull(afterDelete);
        Assert.Single(afterDelete);
        Assert.Equal(earlierEvent.Id, afterDelete[0].Id);
    }

    [Fact]
    public void LocalEvidenceStorage_RejectsSiblingPrefixPathTraversal()
    {
        var tempBase = Path.Combine(Path.GetTempPath(), $"jiumi_storage_test_{Guid.NewGuid():N}");
        var rootDir = Path.Combine(tempBase, "evidence");
        try
        {
            Directory.CreateDirectory(rootDir);
            var storage = new JiuMiCaseBoard.Api.Services.LocalEvidenceStorage(
                Microsoft.Extensions.Options.Options.Create(
                    new JiuMiCaseBoard.Api.Options.StorageOptions { EvidenceRoot = rootDir }));

            // Valid child path resolves inside root
            var valid = storage.ResolveAbsolutePath("2026-ER-001/file.pdf");
            Assert.StartsWith(Path.GetFullPath(rootDir) + Path.DirectorySeparatorChar, valid, StringComparison.Ordinal);

            // Sibling directory sharing the same prefix must be rejected
            Assert.Throws<InvalidOperationException>(() => storage.ResolveAbsolutePath("../evidence-other/secret.pdf"));
            // Parent escape must be rejected
            Assert.Throws<InvalidOperationException>(() => storage.ResolveAbsolutePath("../secret.pdf"));
            // Root directory itself must be rejected
            Assert.Throws<InvalidOperationException>(() => storage.ResolveAbsolutePath("."));
        }
        finally
        {
            if (Directory.Exists(tempBase))
            {
                Directory.Delete(tempBase, recursive: true);
            }
        }
    }

    [Fact]
    public async Task CreateCase_ConcurrentRequests_GenerateDistinctSequentialCaseNumbers()
    {
        using var factory = new CaseBoardTestFactory();
        using var editor = await CreateAuthenticatedClientAsync(factory, "hr", "hr123");

        const int parallelCount = 10;
        var tasks = Enumerable.Range(1, parallelCount).Select(i => editor.PostAsJsonAsync("/api/cases", new
        {
            employeeName = $"Concurrent Employee {i}",
            employeeCode = $"EMP-C{i:D3}",
            tenureYears = 1.5m,
            department = "R&D",
            category = "Other",
            stage = "Intake",
            summary = $"Concurrent creation test #{i}"
        })).ToArray();

        var responses = await Task.WhenAll(tasks);
        var caseNumbers = new List<string>();
        foreach (var resp in responses)
        {
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
            var detail = await resp.Content.ReadFromJsonAsync<CaseDetailPayload>(JsonOpts);
            Assert.NotNull(detail);
            caseNumbers.Add(detail!.CaseNo);
        }

        Assert.Equal(parallelCount, caseNumbers.Distinct(StringComparer.Ordinal).Count());
    }

    private sealed record CaseSummaryPayload(
        int Id,
        string CaseNo,
        string EmployeeName,
        string EmployeeCode,
        decimal TenureYears,
        string Department,
        string Category,
        string Stage,
        string? KeyDeadline,
        decimal? EstimatedSeverance,
        string Summary);

    private sealed record CaseDetailPayload(
        int Id,
        string CaseNo,
        string EmployeeName,
        string EmployeeCode,
        decimal TenureYears,
        string Department,
        string Category,
        string Stage,
        string? KeyDeadline,
        decimal? EstimatedSeverance,
        string? SeveranceSnapshotJson,
        string Summary);

    private sealed record EvidencePayload(
        int Id,
        int CaseId,
        string OriginalFileName,
        string StorageRelativePath,
        string Sha256Hash,
        long FileSize,
        string ContentType,
        bool IsChatScreenshot,
        string OcrStatus,
        int SortOrder,
        bool IsArchived);

    private sealed record TimelinePayload(
        int Id,
        int CaseId,
        string EventDate,
        string Description,
        int? LinkedEvidenceId,
        string? LinkedEvidenceFileName,
        bool IsUrgent);
}
