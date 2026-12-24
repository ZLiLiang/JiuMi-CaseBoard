using JiuMiCaseBoard.Api.Abstractions;

namespace JiuMiCaseBoard.Api.Services;

public sealed class StubOcrEngine : IOcrEngine
{
    public Task<OcrEngineResult> RecognizeAsync(string imagePath, CancellationToken ct = default)
    {
        return Task.FromResult(new OcrEngineResult(0, 0, Array.Empty<OcrTextBlock>()));
    }
}
