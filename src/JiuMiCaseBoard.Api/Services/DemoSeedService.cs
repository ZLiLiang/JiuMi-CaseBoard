using System.Text.Json;
using System.Text.Json.Serialization;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace JiuMiCaseBoard.Api.Services;

public sealed record DemoSeedResult(int CasesSeeded, int ScreenshotsSeeded);

public sealed class DemoSeedService(
    CaseBoardDbContext db,
    IEvidenceStorage storage,
    MockWeChatImageGenerator mockWeChatGenerator,
    IOptions<DemoSeedOptions> options)
{
    private static readonly JsonSerializerOptions SnapshotJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<DemoSeedResult?> EnsureSeededOnFirstBootAsync(CancellationToken ct = default)
    {
        if (!options.Value.AutoSeedOnEmpty)
        {
            return null;
        }

        if (await db.Cases.AnyAsync(ct))
        {
            return null;
        }

        return await SeedDemoDataInternalAsync(ct);
    }

    public async Task<DemoSeedResult> ResetDemoDataAsync(CancellationToken ct = default)
    {
        await ClearAllDataAsync(ct);
        return await SeedDemoDataInternalAsync(ct);
    }

    public async Task ClearAllDataAsync(CancellationToken ct = default)
    {
        var messages = await db.ChatOcrMessages.ToListAsync(ct);
        if (messages.Count > 0)
        {
            db.ChatOcrMessages.RemoveRange(messages);
        }

        var events = await db.TimelineEvents.ToListAsync(ct);
        if (events.Count > 0)
        {
            db.TimelineEvents.RemoveRange(events);
        }

        var files = await db.EvidenceFiles.ToListAsync(ct);
        if (files.Count > 0)
        {
            db.EvidenceFiles.RemoveRange(files);
        }

        var cases = await db.Cases.ToListAsync(ct);
        if (cases.Count > 0)
        {
            db.Cases.RemoveRange(cases);
        }

        await db.SaveChangesAsync(ct);
        await storage.ClearAllAsync(ct);
    }

    private async Task<DemoSeedResult> SeedDemoDataInternalAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var year = today.Year;

        // 1. Investigation stage — Urgent deadline (+3 days) + 3 mock WeChat PNGs
        var (sev1, snap1) = BuildSeverance(
            monthlyWage: 24000m,
            tenureYears: 4.6m,
            mode: SeveranceMode.N,
            note: "演示测算：初步法定 N 补偿预估");

        var case1 = new CaseRecord
        {
            CaseNo = $"{year}-ER-001",
            EmployeeName = "陈晨 / Chen Chen",
            EmployeeCode = "EMP-1001",
            TenureYears = 4.6m,
            Department = "R&D",
            Category = CaseCategory.DisciplinaryInvestigation,
            Stage = CaseStage.Investigation,
            KeyDeadline = today.AddDays(3),
            EstimatedSeverance = sev1,
            SeveranceSnapshotJson = snap1,
            Summary = "考勤异常与绩效复核调查案件（演示数据）。已收集 3 张微信沟通截图并完成离线 OCR 索引，需在 3 日内完成核实面谈。",
            CreatedAt = now.AddDays(-8),
            UpdatedAt = now.AddHours(-3)
        };

        // 2. Negotiation stage — Urgent deadline (+5 days)
        var (sev2, snap2) = BuildSeverance(
            monthlyWage: 18500m,
            tenureYears: 3.2m,
            mode: SeveranceMode.NPlusOne,
            adjustment: 5000m,
            note: "演示测算：协商解除 N+1 含过渡关怀金");

        var case2 = new CaseRecord
        {
            CaseNo = $"{year}-ER-002",
            EmployeeName = "林岚 / Lin Lan",
            EmployeeCode = "EMP-1002",
            TenureYears = 3.2m,
            Department = "Sales",
            Category = CaseCategory.MutualSeparation,
            Stage = CaseStage.Negotiation,
            KeyDeadline = today.AddDays(5),
            EstimatedSeverance = sev2,
            SeveranceSnapshotJson = snap2,
            Summary = "区域架构调整引发的协商解除方案沟通（演示数据）。双方就补偿方案与离职交接日期进入第二轮协商。",
            CreatedAt = now.AddDays(-14),
            UpdatedAt = now.AddHours(-6)
        };

        // 3. Arbitration stage — Non-urgent deadline (+20 days)
        var (sev3, snap3) = BuildSeverance(
            monthlyWage: 22000m,
            tenureYears: 6.8m,
            mode: SeveranceMode.TwoN,
            note: "演示测算：仲裁阶段 2N 风险敞口评估");

        var case3 = new CaseRecord
        {
            CaseNo = $"{year}-ER-003",
            EmployeeName = "周明 / Zhou Ming",
            EmployeeCode = "EMP-1003",
            TenureYears = 6.8m,
            Department = "Operations",
            Category = CaseCategory.LaborArbitration,
            Stage = CaseStage.Arbitration,
            KeyDeadline = today.AddDays(20),
            EstimatedSeverance = sev3,
            SeveranceSnapshotJson = snap3,
            Summary = "劳动合同解除争议已收到仲裁开庭通知（演示数据）。正整理考勤、培训与沟通证据包准备答辩。",
            CreatedAt = now.AddDays(-32),
            UpdatedAt = now.AddDays(-1)
        };

        // 4. Closed stage — Closed this year
        var (sev4, snap4) = BuildSeverance(
            monthlyWage: 16000m,
            tenureYears: 2.4m,
            mode: SeveranceMode.N,
            note: "演示测算：合同到期不续签法定 N 补偿已结清");

        var yearStart = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var closedUpdatedAt = now.AddDays(-10) < yearStart ? yearStart : now.AddDays(-10);

        var case4 = new CaseRecord
        {
            CaseNo = $"{year}-ER-004",
            EmployeeName = "王宁 / Wang Ning",
            EmployeeCode = "EMP-1004",
            TenureYears = 2.4m,
            Department = "Finance",
            Category = CaseCategory.ContractRenewal,
            Stage = CaseStage.Closed,
            KeyDeadline = today.AddDays(-12),
            EstimatedSeverance = sev4,
            SeveranceSnapshotJson = snap4,
            Summary = "固定期限合同到期终止并完成离职交接与经济补偿支付（演示数据），全套签收文件已归档结案。",
            CreatedAt = now.AddDays(-45),
            UpdatedAt = closedUpdatedAt
        };

        db.Cases.AddRange(case1, case2, case3, case4);
        await db.SaveChangesAsync(ct);

        // Generate and persist 3 procedural mock WeChat PNG screenshots on Case 1
        var mockScreenshots = mockWeChatGenerator.GenerateDemoWeChatScreenshots();
        var storedEvidenceList = new List<EvidenceFile>();

        for (int i = 0; i < mockScreenshots.Count; i++)
        {
            var mock = mockScreenshots[i];
            await using var ms = new MemoryStream(mock.PngBytes, writable: false);
            var stored = await storage.SaveImmutableAsync(case1.CaseNo, mock.FileName, ms, ct);

            var evidence = new EvidenceFile
            {
                CaseId = case1.Id,
                OriginalFileName = mock.FileName,
                StorageRelativePath = stored.StorageRelativePath,
                Sha256Hash = stored.Sha256Hash,
                FileSize = stored.FileSize,
                ContentType = "image/png",
                IsChatScreenshot = true,
                OcrStatus = OcrStatus.Completed,
                SortOrder = i + 1,
                IsArchived = false,
                UploadedAt = now.AddDays(-6).AddMinutes(i * 10)
            };

            db.EvidenceFiles.Add(evidence);
            await db.SaveChangesAsync(ct);
            storedEvidenceList.Add(evidence);

            for (int seq = 0; seq < mock.Bubbles.Count; seq++)
            {
                var bubble = mock.Bubbles[seq];
                db.ChatOcrMessages.Add(new ChatOcrMessage
                {
                    CaseId = case1.Id,
                    EvidenceFileId = evidence.Id,
                    SequenceNo = seq + 1,
                    SpeakerRole = bubble.SpeakerRole,
                    MessageTimeText = bubble.MessageTimeText,
                    TextContent = bubble.TextContent,
                    Confidence = bubble.Confidence,
                    BboxJson = bubble.BboxJson,
                    IsHumanEdited = false,
                    IsDeleted = false
                });
            }
        }

        // Seed chronological timeline events across all 4 cases
        db.TimelineEvents.AddRange(
            new TimelineEvent
            {
                CaseId = case1.Id,
                EventDate = today.AddDays(-6),
                Description = "归档 3 张微信沟通截图并完成离线 OCR 识别与对话结构化",
                LinkedEvidenceId = storedEvidenceList[0].Id,
                IsUrgent = false,
                CreatedAt = now.AddDays(-6)
            },
            new TimelineEvent
            {
                CaseId = case1.Id,
                EventDate = today.AddDays(-3),
                Description = "完成首轮核实面谈，员工提出书面绩效与加班核对诉求",
                LinkedEvidenceId = storedEvidenceList[1].Id,
                IsUrgent = false,
                CreatedAt = now.AddDays(-3)
            },
            new TimelineEvent
            {
                CaseId = case1.Id,
                EventDate = today.AddDays(3),
                Description = "关键节点：完成复核结论并向员工反馈协商方案",
                LinkedEvidenceId = storedEvidenceList[2].Id,
                IsUrgent = true,
                CreatedAt = now.AddDays(-1)
            },
            new TimelineEvent
            {
                CaseId = case2.Id,
                EventDate = today.AddDays(-10),
                Description = "发出协商解除初步方案（N+1）并约谈说明交接安排",
                IsUrgent = false,
                CreatedAt = now.AddDays(-10)
            },
            new TimelineEvent
            {
                CaseId = case2.Id,
                EventDate = today.AddDays(5),
                Description = "关键节点：协商解除协议签署确认截止日",
                IsUrgent = true,
                CreatedAt = now.AddDays(-2)
            },
            new TimelineEvent
            {
                CaseId = case3.Id,
                EventDate = today.AddDays(-18),
                Description = "签收劳动人事争议仲裁委员会应诉通知书及举证通知",
                IsUrgent = true,
                CreatedAt = now.AddDays(-18)
            },
            new TimelineEvent
            {
                CaseId = case3.Id,
                EventDate = today.AddDays(20),
                Description = "仲裁庭审举证及答辩开庭日期",
                IsUrgent = false,
                CreatedAt = now.AddDays(-5)
            },
            new TimelineEvent
            {
                CaseId = case4.Id,
                EventDate = today.AddDays(-25),
                Description = "提前 30 日送达劳动合同到期不续签书面通知",
                IsUrgent = false,
                CreatedAt = now.AddDays(-25)
            },
            new TimelineEvent
            {
                CaseId = case4.Id,
                EventDate = today.AddDays(-10),
                Description = "完成工作交接、经济补偿支付及离职证明签收，案件正式结案",
                IsUrgent = false,
                CreatedAt = now.AddDays(-10)
            });

        await db.SaveChangesAsync(ct);

        return new DemoSeedResult(4, storedEvidenceList.Count);
    }

    private static (decimal Total, string SnapshotJson) BuildSeverance(
        decimal monthlyWage,
        decimal tenureYears,
        SeveranceMode mode,
        decimal adjustment = 0m,
        string? note = null)
    {
        var input = new SeveranceCalculationInput(
            MonthlyWage: monthlyWage,
            TenureYears: tenureYears,
            Mode: mode,
            CustomMultiplier: null,
            RoundingRule: TenureRoundingRule.StatutoryHalfYear,
            ThreeTimesAvgWageCap: 36000m,
            ApplyWageCap: true,
            ApplyTwelveYearCap: true,
            ApplyNoticePayCap: false,
            CustomAdjustment: adjustment,
            AdjustmentNote: note);

        var result = SeveranceCalculator.Calculate(input);
        var snapshot = new SeveranceSnapshot(input, result, DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(snapshot, SnapshotJsonOptions);
        return (result.GrandTotal, json);
    }
}
