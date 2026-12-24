using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Options;
using Microsoft.Extensions.Options;
using RapidOcrNet;
using SkiaSharp;

namespace JiuMiCaseBoard.Api.Services;

public sealed class RapidOcrNetEngine(
    IOptions<OcrOptions> options,
    ILogger<RapidOcrNetEngine> logger) : IOcrEngine, IDisposable
{
    private const string DetFileName = "ch_PP-OCRv5_mobile_det.onnx";
    private const string ClsFileName = "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx";
    private const string RecFileName = "ch_PP-OCRv5_rec_mobile.onnx";
    private const string KeysFileName = "ppocrv5_dict.txt";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private RapidOcr? _ocr;
    private bool _disposed;

    public async Task<OcrEngineResult> RecognizeAsync(string imagePath, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            throw new FileNotFoundException("OCR source image not found.", imagePath);
        }

        await _gate.WaitAsync(ct);
        try
        {
            var ocr = EnsureInitialized();
            return await Task.Run(() => RunDetection(ocr, imagePath), ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    private OcrEngineResult RunDetection(RapidOcr ocr, string imagePath)
    {
        using var bitmap = SKBitmap.Decode(imagePath)
            ?? throw new InvalidOperationException($"Failed to decode image '{imagePath}' for OCR.");

        var ocrOptions = RapidOcrOptions.Default with
        {
            DoAngle = false
        };

        var result = ocr.Detect(bitmap, ocrOptions);
        var blocks = new List<OcrTextBlock>(result.TextBlocks?.Length ?? 0);

        if (result.TextBlocks is not null)
        {
            foreach (var tb in result.TextBlocks)
            {
                if (string.IsNullOrWhiteSpace(tb.Text))
                {
                    continue;
                }

                var points = tb.BoxPoints?.Select(p => new OcrPoint(p.X, p.Y)).ToList() ?? [];
                var confidence = tb.CharScores is { Length: > 0 }
                    ? tb.CharScores.Average()
                    : 0f;

                blocks.Add(new OcrTextBlock(tb.Text.Trim(), points, confidence));
            }
        }

        return new OcrEngineResult(bitmap.Width, bitmap.Height, blocks);
    }

    private RapidOcr EnsureInitialized()
    {
        if (_ocr is not null)
        {
            return _ocr;
        }

        var baseDir = AppContext.BaseDirectory;
        var customDir = options.Value.ModelsDirectory;

        var detPath = ResolveModelPath(DetFileName, customDir, Path.Combine(baseDir, "models", "v5"), Path.Combine(baseDir, "Models", "ocr"));
        var clsPath = ResolveModelPath(ClsFileName, customDir, Path.Combine(baseDir, "models", "v5"), Path.Combine(baseDir, "Models", "ocr"));
        var recPath = ResolveModelPath(RecFileName, customDir, Path.Combine(baseDir, "Models", "ocr"), Path.Combine(baseDir, "models", "ocr"), Path.Combine(baseDir, "models", "v5"));
        var keysPath = ResolveModelPath(KeysFileName, customDir, Path.Combine(baseDir, "Models", "ocr"), Path.Combine(baseDir, "models", "ocr"), Path.Combine(baseDir, "models", "v5"));

        logger.LogInformation(
            "Initializing RapidOcrNet with det={Det}, cls={Cls}, rec={Rec}, keys={Keys}",
            detPath, clsPath, recPath, keysPath);

        var ocr = new RapidOcr();
        using var sessionOptions = RapidOcr.GetDefaultSessionOptions(options.Value.NumThreads);
        ocr.InitModels(detPath, clsPath, recPath, keysPath, sessionOptions);
        _ocr = ocr;
        return _ocr;
    }

    private static string ResolveModelPath(string fileName, string? customDir, params string[] fallbackDirs)
    {
        if (!string.IsNullOrWhiteSpace(customDir))
        {
            var customCandidate = Path.Combine(customDir, fileName);
            if (File.Exists(customCandidate))
            {
                return customCandidate;
            }
        }

        foreach (var dir in fallbackDirs)
        {
            var candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"Required offline OCR model '{fileName}' was not found in configured or output model directories.",
            fileName);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _ocr?.Dispose();
        _ocr = null;
        _gate.Dispose();
    }
}
