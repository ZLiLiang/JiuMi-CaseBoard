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
                var lockedMessages = existingMessages.Where(m => m.IsHumanEdited).ToList();
                var autoMessages = existingMessages.Where(m => !m.IsHumanEdited).ToList();

                if (autoMessages.Count > 0)
                {
                    db.ChatOcrMessages.RemoveRange(autoMessages);
                }

                var lockedSequenceNumbers = lockedMessages.Select(m => m.SequenceNo).ToHashSet();

                foreach (var item in clustered)
                {
                    if (lockedSequenceNumbers.Contains(item.SequenceNo))
                    {
                        continue;
                    }

                    db.ChatOcrMessages.Add(ToEntity(job.CaseId, job.EvidenceFileId, item));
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
