using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Services;

public sealed class LocalAuthProvider(
    CaseBoardDbContext db,
    IPasswordHasher<UserAccount> passwordHasher) : IAuthProvider
{
    public async Task<AuthResult?> AuthenticateAsync(string username, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var normalized = username.Trim();
        var user = await db.UserAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == normalized, ct);

        if (user is null)
        {
            return null;
        }

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded
            ? new AuthResult(user.Username, user.Role)
            : null;
    }
}
