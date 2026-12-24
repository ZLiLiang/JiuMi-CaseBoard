using System.Net;
using System.Net.Http.Json;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Options;
using JiuMiCaseBoard.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace JiuMiCaseBoard.Tests;

public class BootAndDiTests
{
    [Fact]
    public async Task HealthEndpoint_ReturnsOk_AndSqliteWalModeIsEnabled()
    {
        using var factory = new CaseBoardTestFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<HealthPayload>();
        Assert.NotNull(payload);
        Assert.Equal("ok", payload.Status);
        Assert.Equal("Sqlite", payload.DatabaseProvider);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CaseBoardDbContext>();
        await db.Database.OpenConnectionAsync();
        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        var mode = (await cmd.ExecuteScalarAsync())?.ToString();
        Assert.Equal("wal", mode, ignoreCase: true);
    }

    [Fact]
    public void DiContainer_RegistersExtensibilitySeams_AndPlaceholderOptions()
    {
        using var factory = new CaseBoardTestFactory();
        using var scope = factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAuthProvider>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IEvidenceStorage>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IOcrEngine>());

        var storageOpts = scope.ServiceProvider.GetRequiredService<IOptions<StorageOptions>>().Value;
        Assert.NotNull(storageOpts.SmbReadOnly);
        Assert.False(storageOpts.SmbReadOnly.Enabled);

        var authOpts = scope.ServiceProvider.GetRequiredService<IOptions<AuthOptions>>().Value;
        Assert.NotNull(authOpts.ActiveDirectory);
        Assert.False(authOpts.ActiveDirectory.Enabled);
    }

    [Fact]
    public void DatabaseSetup_SupportsSqlServerProviderConfiguration()
    {
        var services = new ServiceCollection();
        var dbOptions = new DatabaseOptions
        {
            Provider = "SqlServer",
            ConnectionString = "Server=(localdb)\\mssqllocaldb;Database=JiuMiCaseBoardTest;Trusted_Connection=True;"
        };

        services.AddCaseBoardDatabase(dbOptions);
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CaseBoardDbContext>();

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", db.Database.ProviderName);
    }

    private sealed record HealthPayload(string Status, string DatabaseProvider);
}
