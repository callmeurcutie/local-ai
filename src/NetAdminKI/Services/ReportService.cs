using System.Globalization;
using System.Text;
using NetAdminKI.Data.Entities;
using NetAdminKI.Data.Repositories;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Erstellt Statusberichte – auf Wunsch oder automatisch im eingestellten Intervall –
/// und speichert sie in der Tabelle "reports".
/// </summary>
public class ReportService
{
    public static readonly string[] Intervals = { "Aus", "Stündlich", "Täglich", "Wöchentlich" };

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private readonly ReportRepository _reports;
    private readonly SettingsRepository _settings;
    private readonly FindingRepository _findings;
    private readonly MachineMonitor _monitor;
    private readonly LlamaCppClient _llama;
    private readonly LlamaSettings _llamaSettings;
    private readonly ILogger<ReportService> _log;

    // Ohne vorherigen automatischen Bericht zählt das Intervall ab Programmstart.
    private readonly DateTime _startedUtc = DateTime.UtcNow;

    public ReportService(ReportRepository reports, SettingsRepository settings, FindingRepository findings,
        MachineMonitor monitor, LlamaCppClient llama, LlamaSettings llamaSettings, ILogger<ReportService> log)
    {
        _reports = reports;
        _settings = settings;
        _findings = findings;
        _monitor = monitor;
        _llama = llama;
        _llamaSettings = llamaSettings;
        _log = log;
    }

    public static TimeSpan? SpanOf(string interval) => interval switch
    {
        "Stündlich" => TimeSpan.FromHours(1),
        "Täglich" => TimeSpan.FromDays(1),
        "Wöchentlich" => TimeSpan.FromDays(7),
        _ => null
    };

    /// <summary>Nächster automatischer Bericht (UTC) oder null, wenn ausgeschaltet.</summary>
    public async Task<DateTime?> GetNextRunUtcAsync(CancellationToken ct = default)
    {
        var interval = await _settings.GetReportIntervalAsync(ct);
        if (SpanOf(interval) is not { } span) return null;

        var last = await _reports.GetLastCreatedAtAsync(onlyAutomatic: true, ct) ?? _startedUtc;
        return last + span;
    }

    public async Task<bool> IsDueAsync(DateTime nowUtc, CancellationToken ct = default) =>
        await GetNextRunUtcAsync(ct) is { } next && nowUtc >= next;

    public async Task<ReportEntity> GenerateAsync(ReportTrigger trigger, CancellationToken ct = default)
    {
        var nowUtc = DateTime.UtcNow;
        var statuses = _monitor.Statuses;
        var open = await _findings.GetOpenAsync(ct: ct);
        var lastReport = await _reports.GetLastCreatedAtAsync(onlyAutomatic: false, ct);

        var report = new ReportEntity
        {
            CreatedAt = nowUtc,
            Trigger = trigger,
            PeriodFrom = lastReport ?? nowUtc.AddDays(-1),
            PeriodTo = nowUtc,
            MachinesTotal = statuses.Count,
            MachinesOnline = statuses.Count(s => s.Online == true),
            OpenFindings = open.Count,
            CriticalFindings = open.Count(f => f.Severity == Severity.Kritisch)
        };

        string body;
        if (_llamaSettings.UseAi)
        {
            try
            {
                body = await _llama.CompleteAsync(new[]
                {
                    new ChatMessage("system",
                        "Du bist ein Netzwerkadministrator. Schreibe aus den gelieferten Fakten einen kurzen, " +
                        "sachlichen Statusbericht auf Deutsch in Markdown mit den Abschnitten: " +
                        "## Zusammenfassung, ## Maschinen, ## Auffälligkeiten, ## Empfohlene Maßnahmen. " +
                        "Erfinde keine Fakten. Nenne Prioritäten (zuerst Kritisches)."),
                    new ChatMessage("user", BuildFacts(report, statuses, open))
                }, ct: ct);
                report.UsedAi = true;
                report.ModelName = _llamaSettings.Model;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "KI-Bericht fehlgeschlagen, nutze Vorlage");
                body = BuildTemplate(report, statuses, open) +
                       $"\n\nHinweis: KI nicht erreichbar ({ex.Message}) – Bericht wurde aus einer Vorlage erstellt.";
            }
        }
        else
        {
            body = BuildTemplate(report, statuses, open);
        }

        report.Markdown = $"# Statusbericht {Local(nowUtc)}\n\n" + body.Trim();
        return await _reports.AddAsync(report, ct);
    }

    private static string Local(DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm", De);

    /// <summary>Fakten, die dem Modell übergeben werden (nur lokale Daten).</summary>
    private static string BuildFacts(ReportEntity r, IReadOnlyList<MachineStatus> statuses, List<FindingEntity> open)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Zeitraum: {Local(r.PeriodFrom)} bis {Local(r.PeriodTo)}");
        sb.AppendLine("Maschinen:");
        foreach (var s in statuses)
        {
            var state = s.Online switch { true => $"online ({s.PingMs} ms)", false => "NICHT erreichbar", _ => "nicht geprüft" };
            sb.AppendLine($"- {s.Machine.Name} ({s.Machine.Role}, {s.Machine.Host}): {state}");
        }

        sb.AppendLine("Offene Auffälligkeiten:");
        if (open.Count == 0) sb.AppendLine("- keine");
        foreach (var f in open.Take(30))
            sb.AppendLine($"- [{f.Severity}] {f.SourceName} – {f.Category}: {f.Title}. {f.Explanation}");
        return sb.ToString();
    }

    private static string BuildTemplate(ReportEntity r, IReadOnlyList<MachineStatus> statuses, List<FindingEntity> open)
    {
        var sb = new StringBuilder();

        sb.AppendLine("## Zusammenfassung");
        sb.AppendLine($"{r.MachinesOnline} von {r.MachinesTotal} Maschinen sind erreichbar. " +
                      $"Es sind {r.OpenFindings} Auffälligkeit(en) offen, davon {r.CriticalFindings} kritisch.");
        sb.AppendLine();

        sb.AppendLine("## Maschinen");
        if (statuses.Count == 0) sb.AppendLine("- Keine aktiven Maschinen registriert.");
        foreach (var s in statuses)
        {
            var state = s.Online switch { true => $"online, {s.PingMs} ms", false => "**nicht erreichbar**", _ => "nicht geprüft" };
            sb.AppendLine($"- **{s.Machine.Name}** ({s.Machine.Role}): {state}");
        }
        sb.AppendLine();

        sb.AppendLine("## Auffälligkeiten");
        if (open.Count == 0) sb.AppendLine("- Keine offenen Auffälligkeiten.");
        foreach (var group in open.GroupBy(f => f.Category))
            sb.AppendLine($"- **{group.Key}**: {group.Count()} offen " +
                          $"({string.Join(", ", group.Select(f => f.SourceName).Distinct())})");
        sb.AppendLine();

        sb.AppendLine("## Empfohlene Maßnahmen");
        var withSteps = open.Where(f => f.Steps.Count > 0).Take(5).ToList();
        if (withSteps.Count == 0) sb.AppendLine("- Keine Maßnahmen erforderlich.");
        foreach (var f in withSteps)
            sb.AppendLine($"- [{f.Severity}] {f.SourceName}: {f.Steps[0]}");
        if (statuses.Any(s => s.Online == false))
            sb.AppendLine("- Nicht erreichbare Maschinen prüfen (Strom, Netzwerkkabel, Switch-Port).");

        return sb.ToString();
    }
}
