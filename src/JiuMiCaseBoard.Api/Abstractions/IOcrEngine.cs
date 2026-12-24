namespace JiuMiCaseBoard.Api.Abstractions;

public sealed record OcrPoint(int X, int Y);

public sealed record OcrTextBlock(
    string Text,
    IReadOnlyList<OcrPoint> BoxPoints,
    float Confidence);

public sealed record OcrEngineResult(
    int ImageWidth,
    int ImageHeight,
    IReadOnlyList<OcrTextBlock> Blocks);

public interface IOcrEngine
{
    Task<OcrEngineResult> RecognizeAsync(string imagePath, CancellationToken ct = default);
}
