using System.Threading.Channels;

namespace JiuMiCaseBoard.Api.Services;

public sealed record OcrJob(int CaseId, int EvidenceFileId, bool ForceOverwrite);

public interface IOcrJobQueue
{
    ValueTask EnqueueAsync(OcrJob job, CancellationToken ct = default);
    IAsyncEnumerable<OcrJob> DequeueAllAsync(CancellationToken ct = default);
}

public sealed class ChannelOcrJobQueue : IOcrJobQueue
{
    private readonly Channel<OcrJob> _channel = Channel.CreateUnbounded<OcrJob>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public ValueTask EnqueueAsync(OcrJob job, CancellationToken ct = default) =>
        _channel.Writer.WriteAsync(job, ct);

    public IAsyncEnumerable<OcrJob> DequeueAllAsync(CancellationToken ct = default) =>
        _channel.Reader.ReadAllAsync(ct);
}
