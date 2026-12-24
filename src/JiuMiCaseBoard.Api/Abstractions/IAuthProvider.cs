namespace JiuMiCaseBoard.Api.Abstractions;

public sealed record AuthResult(string Username, string Role);

public interface IAuthProvider
{
    Task<AuthResult?> AuthenticateAsync(string username, string password, CancellationToken ct = default);
}
