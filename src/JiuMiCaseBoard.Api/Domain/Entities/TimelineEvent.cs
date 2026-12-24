namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class TimelineEvent
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public DateOnly EventDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public int? LinkedEvidenceId { get; set; }
    public bool IsUrgent { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public CaseRecord? Case { get; set; }
    public EvidenceFile? LinkedEvidence { get; set; }
}
