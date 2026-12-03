using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using NetAdminKI.Components;
using NetAdminKI.Data;
using NetAdminKI.Data.Repositories;
using NetAdminKI.Models;
using NetAdminKI.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// --- Konfiguration aus appsettings.json --------------------------------------
var llamaSettings = builder.Configuration.GetSection("LlamaCpp").Get<LlamaSettings>() ?? new LlamaSettings();
builder.Services.AddSingleton(llamaSettings);

// Maschinen aus appsettings.json werden nur beim ersten Start in die leere Tabelle übernommen.
var configuredMachines = builder.Configuration.GetSection("Machines").Get<List<Machine>>() ?? new List<Machine>();
builder.Services.AddSingleton(configuredMachines);

// --- Datenbank (PostgreSQL im Docker-Container) ------------------------------
var connectionString = builder.Configuration.GetConnectionString("NetAdminDb")
    ?? throw new InvalidOperationException("ConnectionStrings:NetAdminDb fehlt.");

builder.Services.AddDbContextFactory<AppDbContext>(o => o
    .UseNpgsql(connectionString)
    .UseSnakeCaseNamingConvention());

builder.Services.AddSingleton<MachineRepository>();
builder.Services.AddSingleton<LogFileRepository>();
builder.Services.AddSingleton<FindingRepository>();
builder.Services.AddSingleton<ReportRepository>();
builder.Services.AddSingleton<SettingsRepository>();

var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    builder.Services.AddDataProtection()
        .SetApplicationName("NetAdminKI")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddHttpClient(LlamaCppClient.HttpClientName, c =>
    c.Timeout = TimeSpan.FromSeconds(Math.Max(30, llamaSettings.TimeoutSeconds)));
builder.Services.AddSingleton<LlamaCppClient>();

builder.Services.AddSingleton<RuleBasedClassifier>();
builder.Services.AddSingleton<LogAnalyzer>();
builder.Services.AddSingleton<LogIngestService>();
builder.Services.AddSingleton<MachineMonitor>();
builder.Services.AddSingleton<ReportService>();
builder.Services.AddSingleton<TestCaseService>();

builder.Services.AddHostedService<MonitorWorker>();     // Ping + llama.cpp-Status, jede Minute
builder.Services.AddHostedService<ReportScheduler>();   // automatische Statusberichte
builder.Services.AddHostedService<RetentionWorker>();   // Rohdateien nach Aufbewahrungsfrist löschen

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();   // Migrationen + Startdaten

app.UseAntiforgery();
app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
