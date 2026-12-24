using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using JiuMiCaseBoard.Api.Abstractions;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed class CaseBundleZipExporter(
    IEvidenceStorage storage,
    ChatOcrPdfExporter ocrPdfExporter,
    ChatTranscriptDocxExporter ocrDocxExporter,
    CaseSummaryExporter summaryExporter)
{
    private const string OriginalsDir = "01_原件只读副本";
    private const string OcrPdfName = "02_聊天记录OCR图文对照.pdf";
    private const string OcrDocxName = "03_聊天记录纪要.docx";
    private const string SummaryPdfName = "04_案卷摘要单.pdf";
    private const string SummaryMdName = "04_案卷摘要单.md";

    public async Task<byte[]> GenerateAsync(
        CaseExportData data,
        ExportLanguage lang,
        CancellationToken ct = default)
    {
        var ocrPdfBytes = await ocrPdfExporter.GenerateAsync(data, lang, ct);
        var ocrDocxBytes = ocrDocxExporter.Generate(data, lang);
        var summaryPdfBytes = summaryExporter.GeneratePdf(data, lang);
        var summaryMdText = summaryExporter.GenerateMarkdown(data, lang);

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            // 01_原件只读副本/ + SHA256SUMS.txt
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shaLines = new List<string>();

            foreach (var ev in data.ActiveEvidenceFiles)
            {
                ct.ThrowIfCancellationRequested();
                await using var sourceStream = await storage.OpenReadAsync(ev.StorageRelativePath, ct);
                if (sourceStream is null)
                {
                    continue;
                }

                var uniqueName = AllocateUniqueFileName(ev.OriginalFileName, usedNames);
                var entry = archive.CreateEntry($"{OriginalsDir}/{uniqueName}", CompressionLevel.Optimal);

                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var entryStream = entry.Open())
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await sourceStream.ReadAsync(buffer, ct)) > 0)
                    {
                        sha.AppendData(buffer, 0, read);
                        await entryStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                }

                var computedHash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                shaLines.Add($"{computedHash}  {uniqueName}");
            }

            var shaManifestContent = shaLines.Count > 0
                ? string.Join("\n", shaLines) + "\n"
                : string.Empty;
            WriteBytesEntry(archive, $"{OriginalsDir}/SHA256SUMS.txt", Encoding.UTF8.GetBytes(shaManifestContent));

            // 02_聊天记录OCR图文对照.pdf
            WriteBytesEntry(archive, OcrPdfName, ocrPdfBytes);

            // 03_聊天记录纪要.docx
            WriteBytesEntry(archive, OcrDocxName, ocrDocxBytes);

            // 04_案卷摘要单.pdf
            WriteBytesEntry(archive, SummaryPdfName, summaryPdfBytes);

            // 04_案卷摘要单.md
            WriteBytesEntry(archive, SummaryMdName, Encoding.UTF8.GetBytes(summaryMdText));
        }

        return ms.ToArray();
    }

    private static void WriteBytesEntry(ZipArchive archive, string entryPath, byte[] bytes)
    {
        var entry = archive.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var entryStream = entry.Open();
        entryStream.Write(bytes, 0, bytes.Length);
    }

    private static string AllocateUniqueFileName(string rawName, HashSet<string> usedNames)
    {
        var safeName = Path.GetFileName(string.IsNullOrWhiteSpace(rawName) ? "evidence.bin" : rawName);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "evidence.bin";
        }

        if (usedNames.Add(safeName))
        {
            return safeName;
        }

        var stem = Path.GetFileNameWithoutExtension(safeName);
        var ext = Path.GetExtension(safeName);
        var counter = 2;
        while (true)
        {
            var candidate = $"{stem} ({counter}){ext}";
            if (usedNames.Add(candidate))
            {
                return candidate;
            }
            counter++;
        }
    }
}
