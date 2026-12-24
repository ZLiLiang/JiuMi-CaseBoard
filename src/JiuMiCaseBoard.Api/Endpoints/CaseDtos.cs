using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;

namespace JiuMiCaseBoard.Api.Endpoints;

public sealed record CreateCaseRequest(
    string EmployeeName,
    string? EmployeeCode,
    decimal TenureYears,
    string? Department,
    CaseCategory Category,
    CaseStage Stage,
    DateOnly? KeyDeadline,
    string? Summary);

public sealed record UpdateCaseRequest(
    string EmployeeName,
    string? EmployeeCode,
    decimal TenureYears,
    string? Department,
    CaseCategory Category,
    CaseStage Stage,
    DateOnly? KeyDeadline,
    string? Summary);

public sealed record UpdateCaseStageRequest(CaseStage Stage);

public sealed record CaseSummaryDto(
    int Id,
    string CaseNo,
    string EmployeeName,
    string EmployeeCode,
    decimal TenureYears,
    string Department,
    CaseCategory Category,
    CaseStage Stage,
    DateOnly? KeyDeadline,
    decimal? EstimatedSeverance,
    string Summary,
    int EvidenceCount,
    int ChatScreenshotCount,
    int TimelineCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CaseDetailDto(
    int Id,
    string CaseNo,
    string EmployeeName,
    string EmployeeCode,
    decimal TenureYears,
    string Department,
    CaseCategory Category,
    CaseStage Stage,
    DateOnly? KeyDeadline,
    decimal? EstimatedSeverance,
    string? SeveranceSnapshotJson,
    string Summary,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    List<TimelineEventDto> TimelineEvents,
    List<EvidenceFileDto> EvidenceFiles);

public sealed record TimelineEventDto(
    int Id,
    int CaseId,
    DateOnly EventDate,
    string Description,
    int? LinkedEvidenceId,
    string? LinkedEvidenceFileName,
    bool IsUrgent,
    DateTimeOffset CreatedAt);

public sealed record EvidenceFileDto(
    int Id,
    int CaseId,
    string OriginalFileName,
    string StorageRelativePath,
    string Sha256Hash,
    long FileSize,
    string ContentType,
    bool IsChatScreenshot,
    OcrStatus OcrStatus,
    string? OcrError,
    int SortOrder,
    bool IsArchived,
    DateTimeOffset UploadedAt);

public static class CaseDtoMapper
{
    public static CaseSummaryDto ToSummary(CaseRecord c, int evidenceCount, int chatCount, int timelineCount) =>
        new(
            c.Id,
            c.CaseNo,
            c.EmployeeName,
            c.EmployeeCode,
            c.TenureYears,
            c.Department,
            c.Category,
            c.Stage,
            c.KeyDeadline,
            c.EstimatedSeverance,
            c.Summary,
            evidenceCount,
            chatCount,
            timelineCount,
            c.CreatedAt,
            c.UpdatedAt);

    public static EvidenceFileDto ToDto(EvidenceFile e) =>
        new(
            e.Id,
            e.CaseId,
            e.OriginalFileName,
            e.StorageRelativePath,
            e.Sha256Hash,
            e.FileSize,
            e.ContentType,
            e.IsChatScreenshot,
            e.OcrStatus,
            e.OcrError,
            e.SortOrder,
            e.IsArchived,
            e.UploadedAt);

    public static TimelineEventDto ToDto(TimelineEvent t, string? linkedEvidenceName = null) =>
        new(
            t.Id,
            t.CaseId,
            t.EventDate,
            t.Description,
            t.LinkedEvidenceId,
            linkedEvidenceName ?? t.LinkedEvidence?.OriginalFileName,
            t.IsUrgent,
            t.CreatedAt);
}
