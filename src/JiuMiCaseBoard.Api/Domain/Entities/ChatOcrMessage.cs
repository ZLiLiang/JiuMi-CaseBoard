namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class ChatOcrMessage
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public int EvidenceFileId { get; set; }
    public int SequenceNo { get; set; }
    public SpeakerRole SpeakerRole { get; set; } = SpeakerRole.Employee;
    public string? MessageTimeText { get; set; }
    public string TextContent { get; set; } = string.Empty;
    public double Confidence { get; set; }
    public string BboxJson { get; set; } = "{\"x\":0,\"y\":0,\"w\":0,\"h\":0}";
    public bool IsHumanEdited { get; set; }
    public bool IsDeleted { get; set; }

    public CaseRecord? Case { get; set; }
    public EvidenceFile? EvidenceFile { get; set; }
}
