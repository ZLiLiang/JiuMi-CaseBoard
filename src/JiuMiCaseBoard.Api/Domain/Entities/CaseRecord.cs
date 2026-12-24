namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class CaseRecord
{
    public int Id { get; set; }
    public string CaseNo { get; set; } = string.Empty;
    public string EmployeeName { get; set; } = string.Empty;
    public string EmployeeCode { get; set; } = string.Empty;
    public decimal TenureYears { get; set; }
    public string Department { get; set; } = string.Empty;
    public CaseCategory Category { get; set; } = CaseCategory.MutualSeparation;
    public CaseStage Stage { get; set; } = CaseStage.Intake;
    public DateOnly? KeyDeadline { get; set; }
    public decimal? EstimatedSeverance { get; set; }
    public string? SeveranceSnapshotJson { get; set; }
    public string Summary { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<TimelineEvent> TimelineEvents { get; set; } = [];
    public List<EvidenceFile> EvidenceFiles { get; set; } = [];
}
