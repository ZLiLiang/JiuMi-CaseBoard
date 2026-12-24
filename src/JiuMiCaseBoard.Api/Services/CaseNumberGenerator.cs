using JiuMiCaseBoard.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Services;

public sealed class CaseNumberGenerator
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public Task<string> NextCaseNoAsync(CaseBoardDbContext db, int year, CancellationToken ct = default) =>
        ExecuteWithNextCaseNoAsync(db, year, Task.FromResult, ct);

    public async Task<T> ExecuteWithNextCaseNoAsync<T>(
        CaseBoardDbContext db,
        int year,
        Func<string, Task<T>> action,
        CancellationToken ct = default)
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

            var caseNo = $"{prefix}{maxSeq + 1:D3}";
            return await action(caseNo);
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
