using JiuMiCaseBoard.Api.Domain;

namespace JiuMiCaseBoard.Api.Options;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public string Provider { get; set; } = "Sqlite";
    public string ConnectionString { get; set; } = "Data Source=data/caseboard.db";
}

public sealed class StorageOptions
{
    public const string SectionName = "Storage";

    public string EvidenceRoot { get; set; } = "evidence";
    public string ExportsRoot { get; set; } = "exports";
    public SmbReadOnlyOptions SmbReadOnly { get; set; } = new();
}

public sealed class SmbReadOnlyOptions
{
    public bool Enabled { get; set; }
    public string UncRootPath { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string ServiceAccount { get; set; } = string.Empty;
}

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string Provider { get; set; } = "Local";
    public ActiveDirectoryOptions ActiveDirectory { get; set; } = new();
}

public sealed class ActiveDirectoryOptions
{
    public bool Enabled { get; set; }
    public string LdapServer { get; set; } = string.Empty;
    public int Port { get; set; } = 389;
    public bool UseSsl { get; set; } = true;
    public string BaseDn { get; set; } = string.Empty;
    public string EditorGroupDn { get; set; } = string.Empty;
    public string ViewerGroupDn { get; set; } = string.Empty;
}

public sealed class OcrOptions
{
    public const string SectionName = "Ocr";

    public string? ModelsDirectory { get; set; }
    public int NumThreads { get; set; }
}

public sealed class SeveranceDefaultsOptions
{
    public const string SectionName = "SeveranceDefaults";

    public decimal LocalThreeTimesAvgWageCap { get; set; } = 36000m;
    public TenureRoundingRule DefaultRoundingRule { get; set; } = TenureRoundingRule.StatutoryHalfYear;
    public bool DefaultApplyWageCap { get; set; } = true;
    public bool DefaultApplyTwelveYearCap { get; set; } = true;
    public bool DefaultApplyNoticePayCap { get; set; } = false;
}

public sealed class DemoSeedOptions
{
    public const string SectionName = "DemoSeed";

    public bool AutoSeedOnEmpty { get; set; } = true;
}
