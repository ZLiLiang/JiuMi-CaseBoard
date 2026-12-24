using JiuMiCaseBoard.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Services;

public sealed class CaseNumberGenerator
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<string> NextCaseNoAsync(CaseBoardDbContext db, int year, CancellationToken ct = default)
    {
        await _semaphore.WaitAsync(ct);
        try
        {
            var prefix = $"{year:D4}-ER-";
            var existing = await db.Cases
                .AsNoTracking()
                .Where(c => c.CaseNo.StartsWith(prefix))
                .Select(c => c.CaseNo)
                .ToListAsync(ct);

            var maxSeq = 0;
            foreach (var code in existing)
            {
                var suffix = code[prefix.Length..];
                if (int.TryParse(suffix, out var parsed) && parsed > maxSeq)
                {
                    maxSeq = parsed;
                }
            }

            return $"{prefix}{maxSeq + 1:D3}";
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
