using System.Text.Json.Serialization;
using JiuMiCaseBoard.Api.Abstractions;
using JiuMiCaseBoard.Api.Data;
using JiuMiCaseBoard.Api.Domain;
using JiuMiCaseBoard.Api.Domain.Entities;
using JiuMiCaseBoard.Api.Endpoints;
using JiuMiCaseBoard.Api.Options;
using JiuMiCaseBoard.Api.Services;
using JiuMiCaseBoard.Api.Services.Exports;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.Configure<OcrOptions>(builder.Configuration.GetSection(OcrOptions.SectionName));
builder.Services.Configure<SeveranceDefaultsOptions>(builder.Configuration.GetSection(SeveranceDefaultsOptions.SectionName));
builder.Services.Configure<DemoSeedOptions>(builder.Configuration.GetSection(DemoSeedOptions.SectionName));

builder.Services.AddCaseBoardDatabase();

builder.Services.AddScoped<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
builder.Services.AddScoped<IAuthProvider, LocalAuthProvider>();
builder.Services.AddSingleton<IEvidenceStorage, LocalEvidenceStorage>();
builder.Services.AddSingleton<IOcrEngine, RapidOcrNetEngine>();
builder.Services.AddSingleton<IOcrJobQueue, ChannelOcrJobQueue>();
builder.Services.AddHostedService<OcrBackgroundService>();
builder.Services.AddSingleton<CaseNumberGenerator>();
builder.Services.AddSingleton<PdfFontProvider>();
builder.Services.AddSingleton<MockWeChatImageGenerator>();
builder.Services.AddScoped<DemoSeedService>();
builder.Services.AddScoped<ExportDataLoader>();
builder.Services.AddScoped<ChatOcrPdfExporter>();
builder.Services.AddScoped<ChatTranscriptDocxExporter>();
builder.Services.AddScoped<CaseSummaryExporter>();
builder.Services.AddScoped<CaseBundleZipExporter>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "jiumi.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AppPolicies.EditorOnly, policy => policy.RequireRole(AppRoles.Editor));

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", (IOptions<DatabaseOptions> opts) =>
    Results.Ok(new
    {
        status = "ok",
        databaseProvider = string.IsNullOrWhiteSpace(opts.Value.Provider) ? "Sqlite" : opts.Value.Provider
    }));

app.MapAuthEndpoints();
app.MapCaseEndpoints();
app.MapEvidenceEndpoints();
app.MapTimelineEndpoints();
app.MapOcrEndpoints();
app.MapSeveranceEndpoints();
app.MapExportEndpoints();
app.MapDashboardEndpoints();

app.Map("/api/{**slug}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }
