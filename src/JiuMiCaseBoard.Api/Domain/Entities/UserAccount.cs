namespace JiuMiCaseBoard.Api.Domain.Entities;

public sealed class UserAccount
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = AppRoles.Viewer;
    public string? ExternalAdSid { get; set; }
}
