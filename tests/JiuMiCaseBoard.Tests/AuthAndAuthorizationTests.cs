using System.Net;
using System.Net.Http.Json;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JiuMiCaseBoard.Tests;

public class AuthAndAuthorizationTests
{
    [Fact]
    public async Task Unauthenticated_Me_Returns401_WithoutRedirect()
    {
        using var factory = new CaseBoardTestFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithInvalidCredentials_Returns401()
    {
        using var factory = new CaseBoardTestFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "hr", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_IssuesHttpOnlyCookie_AndSupportsMeAndLogout()
    {
        using var factory = new CaseBoardTestFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new { username = "hr", password = "hr123" });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        Assert.True(loginResp.Headers.TryGetValues("Set-Cookie", out var setCookies));
        var authCookie = setCookies.FirstOrDefault(c => c.Contains("jiumi.auth=", StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(authCookie);
        Assert.Contains("httponly", authCookie, StringComparison.OrdinalIgnoreCase);

        var loginUser = await loginResp.Content.ReadFromJsonAsync<UserPayload>();
        Assert.Equal("hr", loginUser?.Username);
        Assert.Equal("Editor", loginUser?.Role);

        var meResp = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
        var meUser = await meResp.Content.ReadFromJsonAsync<UserPayload>();
        Assert.Equal("hr", meUser?.Username);
        Assert.Equal("Editor", meUser?.Role);

        var logoutResp = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, logoutResp.StatusCode);

        var meAfterLogout = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meAfterLogout.StatusCode);
    }

    [Fact]
    public async Task EditorOnlyEndpoint_AllowsEditor_ForbidsViewer_RejectsAnonymous()
    {
        using var factory = new CaseBoardTestFactory();
        var payload = new
        {
            employeeName = "Auth Check Employee",
            employeeCode = "EMP-AUTH",
            tenureYears = 2.0m,
            department = "HR",
            category = "Other",
            stage = "Intake",
            summary = "Authorization policy verification."
        };

        // Anonymous -> 401
        using var anonClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var anonResp = await anonClient.PostAsJsonAsync("/api/cases", payload);
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        // Viewer -> 403
        using var viewerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var viewerLogin = await viewerClient.PostAsJsonAsync("/api/auth/login", new { username = "viewer", password = "viewer123" });
        Assert.Equal(HttpStatusCode.OK, viewerLogin.StatusCode);
        var viewerCheck = await viewerClient.PostAsJsonAsync("/api/cases", payload);
        Assert.Equal(HttpStatusCode.Forbidden, viewerCheck.StatusCode);

        // Editor -> 201 Created
        using var editorClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var editorLogin = await editorClient.PostAsJsonAsync("/api/auth/login", new { username = "hr", password = "hr123" });
        Assert.Equal(HttpStatusCode.OK, editorLogin.StatusCode);
        var editorCheck = await editorClient.PostAsJsonAsync("/api/cases", payload);
        Assert.Equal(HttpStatusCode.Created, editorCheck.StatusCode);
    }

    private sealed record UserPayload(string Username, string Role);
}
