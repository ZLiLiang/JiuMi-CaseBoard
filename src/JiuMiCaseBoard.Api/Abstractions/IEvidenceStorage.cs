namespace JiuMiCaseBoard.Api.Abstractions;

public sealed record StoredEvidenceResult(
    string StorageRelativePath,
    string Sha256Hash,
    long FileSize);

public interface IEvidenceStorage
{
    Task<StoredEvidenceResult> SaveImmutableAsync(
        string caseNo,
        string originalFileName,
        Stream content,
        CancellationToken ct = default);

    Task<Stream?> OpenReadAsync(string storageRelativePath, CancellationToken ct = default);
    Task<bool> ExistsAsync(string storageRelativePath, CancellationToken ct = default);
    string ResolveAbsolutePath(string storageRelativePath);
    Task ClearAllAsync(CancellationToken ct = default);
}
