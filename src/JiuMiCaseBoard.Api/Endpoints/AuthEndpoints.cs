using System.Security.Claims;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace JiuMiCaseBoard.Api.Endpoints;

public static class AuthEndpoints
{
    public sealed record LoginRequest(string Username, string Password);

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", async (
            LoginRequest request,
            IAuthProvider authProvider,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var result = await authProvider.AuthenticateAsync(request.Username, request.Password, ct);
            if (result is null)
            {
                return Results.Unauthorized();
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, result.Username),
                new(ClaimTypes.Role, result.Role)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12)
                });

            return Results.Ok(new { username = result.Username, role = result.Role });
        }).AllowAnonymous();

        group.MapPost("/logout", async (HttpContext httpContext) =>
        {
            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok(new { loggedOut = true });
        });

        group.MapGet("/me", (ClaimsPrincipal user) =>
        {
            var username = user.Identity?.Name ?? string.Empty;
            var role = user.FindFirstValue(ClaimTypes.Role) ?? AppRoles.Viewer;
            return Results.Ok(new { username, role });
        }).RequireAuthorization();

        group.MapPost("/editor-check", (ClaimsPrincipal user) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
            return Results.Ok(new { ok = true, role });
        }).RequireAuthorization(AppPolicies.EditorOnly);

        return group;
    }
}
