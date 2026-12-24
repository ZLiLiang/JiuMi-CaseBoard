namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class EvidenceFile
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StorageRelativePath { get; set; } = string.Empty;
    public string Sha256Hash { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public bool IsChatScreenshot { get; set; }
    public OcrStatus OcrStatus { get; set; } = OcrStatus.None;
    public string? OcrError { get; set; }
    public int SortOrder { get; set; }
    public bool IsArchived { get; set; }
    public DateTimeOffset UploadedAt { get; set; } = DateTimeOffset.UtcNow;

    public CaseRecord? Case { get; set; }
}
