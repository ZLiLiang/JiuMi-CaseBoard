using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Services;

public sealed class OcrBackgroundService(
    IOcrJobQueue queue,
    IServiceScopeFactory scopeFactory,
    IEvidenceStorage storage,
    IOcrEngine ocrEngine,
    ILogger<OcrBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.DequeueAllAsync(stoppingToken))
        {
            await ProcessJobAsync(job, stoppingToken);
        }
    }

    private async Task ProcessJobAsync(OcrJob job, CancellationToken ct)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CaseBoardDbContext>();

            var evidence = await db.EvidenceFiles
                .FirstOrDefaultAsync(
                    e => e.Id == job.EvidenceFileId && e.CaseId == job.CaseId && !e.IsArchived && e.IsChatScreenshot,
                    ct);

            if (evidence is null)
            {
                return;
            }

            evidence.OcrStatus = OcrStatus.Processing;
            evidence.OcrError = null;
            await db.SaveChangesAsync(ct);

            var imagePath = storage.ResolveAbsolutePath(evidence.StorageRelativePath);
            if (!File.Exists(imagePath))
            {
                throw new FileNotFoundException("Evidence screenshot file is missing on disk.", imagePath);
            }

            var rawResult = await ocrEngine.RecognizeAsync(imagePath, ct);
            var clustered = ChatBubbleClusterer.Cluster(rawResult);

            var existingMessages = await db.ChatOcrMessages
                .Where(m => m.CaseId == job.CaseId && m.EvidenceFileId == job.EvidenceFileId)
                .ToListAsync(ct);

            if (job.ForceOverwrite)
            {
                if (existingMessages.Count > 0)
                {
                    db.ChatOcrMessages.RemoveRange(existingMessages);
                }

                foreach (var item in clustered)
                {
                    db.ChatOcrMessages.Add(ToEntity(job.CaseId, job.EvidenceFileId, item));
                }
            }
            else
            {
                var orderedExisting = existingMessages
                    .OrderBy(m => m.SequenceNo)
                    .ThenBy(m => m.Id)
                    .ToList();

                var lockedOcrBySlot = new Dictionary<int, ChatOcrMessage>();
                var manualByPrecedingOcrSlot = new Dictionary<int, List<ChatOcrMessage>>();
                var autoMessagesToRemove = new List<ChatOcrMessage>();
                var ocrSlot = 0;

                foreach (var msg in orderedExisting)
                {
                    if (IsManualMessage(msg))
                    {
                        if (!manualByPrecedingOcrSlot.TryGetValue(ocrSlot, out var list))
                        {
                            list = [];
                            manualByPrecedingOcrSlot[ocrSlot] = list;
                        }
                        list.Add(msg);
                    }
                    else
                    {
                        ocrSlot++;
                        if (msg.IsHumanEdited)
                        {
                            lockedOcrBySlot[ocrSlot] = msg;
                        }
                        else
                        {
                            autoMessagesToRemove.Add(msg);
                        }
                    }
                }

                if (autoMessagesToRemove.Count > 0)
                {
                    db.ChatOcrMessages.RemoveRange(autoMessagesToRemove);
                }

                var merged = new List<ChatOcrMessage>();
                if (manualByPrecedingOcrSlot.TryGetValue(0, out var leadingManual))
                {
                    merged.AddRange(leadingManual);
                }

                var maxSlot = Math.Max(clustered.Count, ocrSlot);
                for (var slot = 1; slot <= maxSlot; slot++)
                {
                    if (lockedOcrBySlot.TryGetValue(slot, out var lockedOcr))
                    {
                        merged.Add(lockedOcr);
                    }
                    else if (slot <= clustered.Count)
                    {
                        var fresh = ToEntity(job.CaseId, job.EvidenceFileId, clustered[slot - 1]);
                        db.ChatOcrMessages.Add(fresh);
                        merged.Add(fresh);
                    }

                    if (manualByPrecedingOcrSlot.TryGetValue(slot, out var trailingManual))
                    {
                        merged.AddRange(trailingManual);
                    }
                }

                for (var i = 0; i < merged.Count; i++)
                {
                    merged[i].SequenceNo = i + 1;
                }
            }

            evidence.OcrStatus = OcrStatus.Completed;
            evidence.OcrError = null;
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "OCR job failed for CaseId={CaseId}, EvidenceFileId={EvidenceFileId}", job.CaseId, job.EvidenceFileId);
            await MarkFailedAsync(job, ex.Message);
        }
    }

    private async Task MarkFailedAsync(OcrJob job, string errorMessage)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CaseBoardDbContext>();
            var evidence = await db.EvidenceFiles
                .FirstOrDefaultAsync(e => e.Id == job.EvidenceFileId && e.CaseId == job.CaseId);

            if (evidence is null)
            {
                return;
            }

            evidence.OcrStatus = OcrStatus.Failed;
            evidence.OcrError = errorMessage.Length > 1000 ? errorMessage[..1000] : errorMessage;
            await db.SaveChangesAsync();
        }
        catch (Exception innerEx)
        {
            logger.LogError(innerEx, "Failed to persist OCR Failed status for EvidenceFileId={EvidenceFileId}", job.EvidenceFileId);
        }
    }

    private static bool IsManualMessage(ChatOcrMessage message) =>
        string.IsNullOrWhiteSpace(message.BboxJson) ||
        message.BboxJson.Equals("{\"x\":0,\"y\":0,\"w\":0,\"h\":0}", StringComparison.Ordinal);

    private static ChatOcrMessage ToEntity(int caseId, int evidenceFileId, ClusteredChatMessage item) =>
        new()
        {
            CaseId = caseId,
            EvidenceFileId = evidenceFileId,
            SequenceNo = item.SequenceNo,
            SpeakerRole = item.SpeakerRole,
            MessageTimeText = item.MessageTimeText,
            TextContent = item.TextContent,
            Confidence = item.Confidence,
            BboxJson = item.BboxJson,
            IsHumanEdited = false,
            IsDeleted = false
        };
}
