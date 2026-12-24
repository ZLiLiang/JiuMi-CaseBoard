using JiuMiCaseBoard.Api.Domain;

namespace JiuMiCaseBoard.Api.Services.Exports;

public enum ExportLanguage
{
    Zh,
    En
}

public static class ExportLocalization
{
    public static ExportLanguage ParseLanguage(string? lang)
    {
        if (!string.IsNullOrWhiteSpace(lang) &&
            lang.Trim().StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return ExportLanguage.En;
        }
        return ExportLanguage.Zh;
    }

    public static string StageLabel(CaseStage stage, ExportLanguage lang) => (stage, lang) switch
    {
        (CaseStage.Intake, ExportLanguage.Zh) => "建档录入",
        (CaseStage.Investigation, ExportLanguage.Zh) => "调查核实",
        (CaseStage.Negotiation, ExportLanguage.Zh) => "协商谈判",
        (CaseStage.Arbitration, ExportLanguage.Zh) => "仲裁/诉讼",
        (CaseStage.Closed, ExportLanguage.Zh) => "已结案",
        (CaseStage.Intake, ExportLanguage.En) => "Intake",
        (CaseStage.Investigation, ExportLanguage.En) => "Investigation",
        (CaseStage.Negotiation, ExportLanguage.En) => "Negotiation",
        (CaseStage.Arbitration, ExportLanguage.En) => "Arbitration",
        (CaseStage.Closed, ExportLanguage.En) => "Closed",
        _ => stage.ToString()
    };

    public static string CategoryLabel(CaseCategory category, ExportLanguage lang) => (category, lang) switch
    {
        (CaseCategory.MutualSeparation, ExportLanguage.Zh) => "协商解除",
        (CaseCategory.PerformanceDispute, ExportLanguage.Zh) => "绩效争议",
        (CaseCategory.DisciplinaryInvestigation, ExportLanguage.Zh) => "违纪调查",
        (CaseCategory.LaborArbitration, ExportLanguage.Zh) => "劳动仲裁",
        (CaseCategory.ContractRenewal, ExportLanguage.Zh) => "合同续签/到期",
        (CaseCategory.Other, ExportLanguage.Zh) => "其他",
        (CaseCategory.MutualSeparation, ExportLanguage.En) => "Mutual Separation",
        (CaseCategory.PerformanceDispute, ExportLanguage.En) => "Performance Dispute",
        (CaseCategory.DisciplinaryInvestigation, ExportLanguage.En) => "Disciplinary Investigation",
        (CaseCategory.LaborArbitration, ExportLanguage.En) => "Labor Arbitration",
        (CaseCategory.ContractRenewal, ExportLanguage.En) => "Contract Renewal",
        (CaseCategory.Other, ExportLanguage.En) => "Other",
        _ => category.ToString()
    };

    public static string SpeakerLabel(SpeakerRole role, ExportLanguage lang) => (role, lang) switch
    {
        (SpeakerRole.HR, ExportLanguage.Zh) => "HR",
        (SpeakerRole.Employee, ExportLanguage.Zh) => "员工",
        (SpeakerRole.Timestamp, ExportLanguage.Zh) => "时间戳",
        (SpeakerRole.System, ExportLanguage.Zh) => "系统提示",
        (SpeakerRole.HR, ExportLanguage.En) => "HR",
        (SpeakerRole.Employee, ExportLanguage.En) => "Employee",
        (SpeakerRole.Timestamp, ExportLanguage.En) => "Timestamp",
        (SpeakerRole.System, ExportLanguage.En) => "System",
        _ => role.ToString()
    };

    public static string SeveranceModeLabel(SeveranceMode mode, ExportLanguage lang) => (mode, lang) switch
    {
        (SeveranceMode.N, ExportLanguage.Zh) => "N（法定经济补偿）",
        (SeveranceMode.NPlusOne, ExportLanguage.Zh) => "N+1（含代通知金）",
        (SeveranceMode.TwoN, ExportLanguage.Zh) => "2N（违法解除赔偿金）",
        (SeveranceMode.Custom, ExportLanguage.Zh) => "自定义倍数",
        (SeveranceMode.N, ExportLanguage.En) => "N (Statutory)",
        (SeveranceMode.NPlusOne, ExportLanguage.En) => "N+1 (With Notice Pay)",
        (SeveranceMode.TwoN, ExportLanguage.En) => "2N (Punitive / Unlawful)",
        (SeveranceMode.Custom, ExportLanguage.En) => "Custom Multiplier",
        _ => mode.ToString()
    };

    public static string BreakdownKeyLabel(string key, ExportLanguage lang) => (key, lang) switch
    {
        ("statutorySeverance", ExportLanguage.Zh) => "法定经济补偿 / 赔偿金",
        ("noticePay", ExportLanguage.Zh) => "代通知金（+1）",
        ("customAdjustment", ExportLanguage.Zh) => "自定义调整项",
        ("statutorySeverance", ExportLanguage.En) => "Statutory Severance",
        ("noticePay", ExportLanguage.En) => "Notice Pay (+1)",
        ("customAdjustment", ExportLanguage.En) => "Custom Adjustment",
        _ => key
    };

    public static string PageNumber(int current, int total, ExportLanguage lang) =>
        lang == ExportLanguage.En
            ? $"Page {current} / {total}"
            : $"第 {current} / {total} 页";

    public static ExportLabels GetLabels(ExportLanguage lang) =>
        lang == ExportLanguage.En ? ExportLabels.English : ExportLabels.Chinese;
}

public sealed record ExportLabels(
    string OcrPdfTitle,
    string OcrDocxTitle,
    string CaseSummaryTitle,
    string CaseNo,
    string EmployeeName,
    string EmployeeCode,
    string Department,
    string TenureYears,
    string Category,
    string Stage,
    string KeyDeadline,
    string EstimatedSeverance,
    string GeneratedAt,
    string ScreenshotSectionPrefix,
    string OriginalScreenshotColumn,
    string ReconstructedDialogueColumn,
    string Sha256Label,
    string HumanEditedTag,
    string NoChatScreenshotsNotice,
    string NoMessagesOnScreenshotNotice,
    string ImageUnavailableNotice,
    string CaseMetadataSection,
    string CaseSummarySection,
    string SeveranceSection,
    string SeveranceBreakdownHeader,
    string TimelineSection,
    string EvidenceArchiveSection,
    string NoTimelineEventsNotice,
    string NoEvidenceFilesNotice,
    string UrgentTag,
    string LinkedEvidenceLabel,
    string NotSetValue,
    string FileNameCol,
    string FileTypeCol,
    string FileSizeCol,
    string ChatScreenshotType,
    string GeneralEvidenceType,
    string ContinuationSuffix,
    string FieldCol,
    string ValueCol,
    string SeveranceModeLabel,
    string AdjustmentNoteLabel)
{
    public static readonly ExportLabels Chinese = new(
        OcrPdfTitle: "聊天记录 OCR 图文对照证据汇编",
        OcrDocxTitle: "聊天记录结构化文字纪要",
        CaseSummaryTitle: "员工关系案卷摘要单",
        CaseNo: "案号",
        EmployeeName: "员工姓名",
        EmployeeCode: "工号",
        Department: "部门",
        TenureYears: "司龄（年）",
        Category: "案件类型",
        Stage: "当前阶段",
        KeyDeadline: "关键截止日",
        EstimatedSeverance: "预估赔偿金额",
        GeneratedAt: "导出时间 (UTC)",
        ScreenshotSectionPrefix: "截图",
        OriginalScreenshotColumn: "原始聊天截图（红框编号定位）",
        ReconstructedDialogueColumn: "结构化还原对话（保留原文与人工校对）",
        Sha256Label: "SHA-256",
        HumanEditedTag: "人工已校对",
        NoChatScreenshotsNotice: "本案当前暂无未归档的聊天截图证据。",
        NoMessagesOnScreenshotNotice: "该截图暂无有效的结构化 OCR 对话记录。",
        ImageUnavailableNotice: "（原图无法解码或不可用）",
        CaseMetadataSection: "一、案件基础信息",
        CaseSummarySection: "二、案情摘要",
        SeveranceSection: "三、赔偿测算与明细快照",
        SeveranceBreakdownHeader: "公式拆解明细",
        TimelineSection: "四、案件时间轴",
        EvidenceArchiveSection: "五、只读原始证据清单（SHA-256 校验）",
        NoTimelineEventsNotice: "暂无时间轴记录。",
        NoEvidenceFilesNotice: "暂无有效原始证据文件。",
        UrgentTag: "紧急",
        LinkedEvidenceLabel: "关联证据",
        NotSetValue: "未设置",
        FileNameCol: "原始文件名",
        FileTypeCol: "类型",
        FileSizeCol: "大小",
        ChatScreenshotType: "聊天截图",
        GeneralEvidenceType: "常规证据",
        ContinuationSuffix: "（续）",
        FieldCol: "字段",
        ValueCol: "内容",
        SeveranceModeLabel: "计算模式",
        AdjustmentNoteLabel: "调整备注");

    public static readonly ExportLabels English = new(
        OcrPdfTitle: "Side-by-Side Chat OCR Evidence Dossier",
        OcrDocxTitle: "Structured Chat Transcript",
        CaseSummaryTitle: "HR Case Summary Sheet",
        CaseNo: "Case No",
        EmployeeName: "Employee Name",
        EmployeeCode: "Employee Code",
        Department: "Department",
        TenureYears: "Tenure (Years)",
        Category: "Category",
        Stage: "Stage",
        KeyDeadline: "Key Deadline",
        EstimatedSeverance: "Estimated Severance",
        GeneratedAt: "Exported At (UTC)",
        ScreenshotSectionPrefix: "Screenshot",
        OriginalScreenshotColumn: "Original Screenshot (Numbered Overlays)",
        ReconstructedDialogueColumn: "Structured Dialogue (Verbatim & Human-Verified)",
        Sha256Label: "SHA-256",
        HumanEditedTag: "Edited",
        NoChatScreenshotsNotice: "No active chat screenshots are attached to this case.",
        NoMessagesOnScreenshotNotice: "No active OCR dialogue messages on this screenshot.",
        ImageUnavailableNotice: "(Original image could not be decoded)",
        CaseMetadataSection: "1. Case Metadata",
        CaseSummarySection: "2. Case Summary",
        SeveranceSection: "3. Severance Estimate & Breakdown",
        SeveranceBreakdownHeader: "Formula Breakdown",
        TimelineSection: "4. Chronological Timeline",
        EvidenceArchiveSection: "5. Read-Only Evidence Inventory (SHA-256)",
        NoTimelineEventsNotice: "No timeline events recorded.",
        NoEvidenceFilesNotice: "No active evidence files attached.",
        UrgentTag: "URGENT",
        LinkedEvidenceLabel: "Linked Evidence",
        NotSetValue: "Not set",
        FileNameCol: "Original File Name",
        FileTypeCol: "Type",
        FileSizeCol: "Size",
        ChatScreenshotType: "Chat Screenshot",
        GeneralEvidenceType: "Evidence",
        ContinuationSuffix: " (cont.)",
        FieldCol: "Field",
        ValueCol: "Value",
        SeveranceModeLabel: "Mode",
        AdjustmentNoteLabel: "Adjustment Note");
}
