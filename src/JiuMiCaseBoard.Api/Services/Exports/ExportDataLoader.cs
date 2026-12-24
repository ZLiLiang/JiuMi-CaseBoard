using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Services.Exports;

public sealed record CaseExportData(
    CaseRecord Case,
    IReadOnlyList<EvidenceFile> ActiveEvidenceFiles,
    IReadOnlyList<EvidenceFile> ChatScreenshots,
    IReadOnlyDictionary<int, IReadOnlyList<ChatOcrMessage>> MessagesByScreenshotId,
    IReadOnlyList<TimelineEvent> TimelineEvents);

public sealed class ExportDataLoader(CaseBoardDbContext db)
{
    public async Task<CaseExportData?> LoadAsync(int caseId, CancellationToken ct = default)
    {
        var caseRecord = await db.Cases
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == caseId, ct);

        if (caseRecord is null)
        {
            return null;
        }

        var activeEvidence = await db.EvidenceFiles
            .AsNoTracking()
            .Where(e => e.CaseId == caseId && !e.IsArchived)
            .OrderBy(e => e.SortOrder)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

        var chatScreenshots = activeEvidence
            .Where(e => e.IsChatScreenshot)
            .OrderBy(e => e.SortOrder)
            .ThenBy(e => e.Id)
            .ToList();

        var screenshotIds = chatScreenshots.Select(s => s.Id).ToList();

        var activeMessages = screenshotIds.Count == 0
            ? []
            : await db.ChatOcrMessages
                .AsNoTracking()
                .Where(m => m.CaseId == caseId && !m.IsDeleted && screenshotIds.Contains(m.EvidenceFileId))
                .OrderBy(m => m.SequenceNo)
                .ThenBy(m => m.Id)
                .ToListAsync(ct);

        var messagesByShot = new Dictionary<int, IReadOnlyList<ChatOcrMessage>>();
        foreach (var shot in chatScreenshots)
        {
            var list = activeMessages
                .Where(m => m.EvidenceFileId == shot.Id)
                .OrderBy(m => m.SequenceNo)
                .ThenBy(m => m.Id)
                .ToList();
            messagesByShot[shot.Id] = list;
        }

        var timelineEvents = await db.TimelineEvents
            .AsNoTracking()
            .Include(t => t.LinkedEvidence)
            .Where(t => t.CaseId == caseId)
            .OrderBy(t => t.EventDate)
            .ThenBy(t => t.Id)
            .ToListAsync(ct);

        return new CaseExportData(
            caseRecord,
            activeEvidence,
            chatScreenshots,
            messagesByShot,
            timelineEvents);
    }
}
