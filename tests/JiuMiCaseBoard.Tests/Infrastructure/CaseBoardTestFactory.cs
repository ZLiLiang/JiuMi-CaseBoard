using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace JiuMiCaseBoard.Tests.Infrastructure;

public sealed class CaseBoardTestFactory : WebApplicationFactory<Program>, IDisposable
{
    private readonly string _tempRoot;
    private readonly Dictionary<string, string?> _extraConfig;

    public string TempRoot => _tempRoot;
    public string DbPath => Path.Combine(_tempRoot, "caseboard.db");
    public string EvidenceRoot => Path.Combine(_tempRoot, "evidence");

    public CaseBoardTestFactory(Dictionary<string, string?>? extraConfig = null)
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"jiumi-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
        Directory.CreateDirectory(EvidenceRoot);
        _extraConfig = extraConfig ?? new Dictionary<string, string?>();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            var overrides = new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["Database:ConnectionString"] = $"Data Source={DbPath}",
                ["Storage:EvidenceRoot"] = EvidenceRoot
            };

            foreach (var kv in _extraConfig)
            {
                overrides[kv.Key] = kv.Value;
            }

            config.AddInMemoryCollection(overrides);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_tempRoot))
        {
            try
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
            catch
            {
                // Best-effort cleanup of temp test directory
            }
        }
    }
}
