using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JiuMiCaseBoard.Api.Data;

public static class DatabaseSetup
{
    public static IServiceCollection AddCaseBoardDatabase(
        this IServiceCollection services,
        DatabaseOptions dbOptions)
    {
        var provider = string.IsNullOrWhiteSpace(dbOptions.Provider) ? "Sqlite" : dbOptions.Provider.Trim();

        if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            services.AddDbContext<CaseBoardDbContext>(options =>
                options.UseSqlServer(dbOptions.ConnectionString));
        }
        else if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            EnsureSqliteDirectoryExists(dbOptions.ConnectionString);
            services.AddSingleton<SqliteWalConnectionInterceptor>();
            services.AddDbContext<CaseBoardDbContext>((sp, options) =>
                options.UseSqlite(dbOptions.ConnectionString)
                       .AddInterceptors(sp.GetRequiredService<SqliteWalConnectionInterceptor>()));
        }
        else
        {
            throw new InvalidOperationException(
                $"Unsupported Database:Provider '{provider}'. Supported values are 'Sqlite' and 'SqlServer'.");
        }

        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CaseBoardDbContext>();
        await db.Database.EnsureCreatedAsync(ct);

        if (!await db.UserAccounts.AnyAsync(ct))
        {
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<UserAccount>>();
            var hrUser = new UserAccount { Username = "hr", Role = AppRoles.Editor };
            hrUser.PasswordHash = hasher.HashPassword(hrUser, "hr123");

            var viewerUser = new UserAccount { Username = "viewer", Role = AppRoles.Viewer };
            viewerUser.PasswordHash = hasher.HashPassword(viewerUser, "viewer123");

            db.UserAccounts.AddRange(hrUser, viewerUser);
            await db.SaveChangesAsync(ct);
        }
    }

    private static void EnsureSqliteDirectoryExists(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!string.IsNullOrWhiteSpace(builder.DataSource) &&
            !builder.DataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(builder.DataSource));
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }
}
