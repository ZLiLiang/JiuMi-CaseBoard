using System.Security.Cryptography;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Options;
using Microsoft.Extensions.Options;

namespace JiuMiCaseBoard.Api.Services;

public sealed class LocalEvidenceStorage(IOptions<StorageOptions> options) : IEvidenceStorage
{
    private readonly string _rootPath = Path.GetFullPath(
        string.IsNullOrWhiteSpace(options.Value.EvidenceRoot) ? "evidence" : options.Value.EvidenceRoot)
        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public async Task<StoredEvidenceResult> SaveImmutableAsync(
        string caseNo,
        string originalFileName,
        Stream content,
        CancellationToken ct = default)
    {
        var safeCaseNo = SanitizeSegment(caseNo);
        var ext = Path.GetExtension(originalFileName);
        var storedFileName = $"{Guid.NewGuid():N}{ext}";
        var relativePath = Path.Combine(safeCaseNo, storedFileName).Replace('\\', '/');
        var fullPath = ResolveAbsolutePath(relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        using var sha256 = SHA256.Create();
        long totalBytes = 0;

        await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            int bytesRead;
            while ((bytesRead = await content.ReadAsync(buffer, ct)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                sha256.TransformBlock(buffer, 0, bytesRead, null, 0);
                totalBytes += bytesRead;
            }
            sha256.TransformFinalBlock([], 0, 0);
        }

        try
        {
            File.SetAttributes(fullPath, File.GetAttributes(fullPath) | FileAttributes.ReadOnly);
        }
        catch
        {
            // Ignore on filesystems that restrict attribute changes
        }

        var hashHex = Convert.ToHexString(sha256.Hash!).ToLowerInvariant();
        return new StoredEvidenceResult(relativePath, hashHex, totalBytes);
    }

    public Task<Stream?> OpenReadAsync(string storageRelativePath, CancellationToken ct = default)
    {
        var fullPath = ResolveAbsolutePath(storageRelativePath);
        if (!File.Exists(fullPath))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult<Stream?>(stream);
    }

    public Task<bool> ExistsAsync(string storageRelativePath, CancellationToken ct = default)
    {
        var fullPath = ResolveAbsolutePath(storageRelativePath);
        return Task.FromResult(File.Exists(fullPath));
    }

    public string ResolveAbsolutePath(string storageRelativePath)
    {
        var combined = Path.GetFullPath(Path.Combine(_rootPath, storageRelativePath));
        var rootWithSep = _rootPath + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(rootWithSep, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Invalid storage relative path.");
        }
        return combined;
    }

    public Task ClearAllAsync(CancellationToken ct = default)
    {
        if (Directory.Exists(_rootPath))
        {
            foreach (var file in Directory.EnumerateFiles(_rootPath, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }
                catch
                {
                    // Best-effort clear read-only bit before demo reset
                }
            }
            Directory.Delete(_rootPath, recursive: true);
        }
        Directory.CreateDirectory(_rootPath);
        return Task.CompletedTask;
    }

    private static string SanitizeSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "unassigned" : cleaned;
    }
}
