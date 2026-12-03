using NetAdminKI.Data.Entities;
using NetAdminKI.Data.Repositories;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>Ergebnis eines Imports bzw. einer Analyse.</summary>
/// <param name="LogFile">Gespeicherte (oder bereits vorhandene) Logdatei.</param>
/// <param name="IsDuplicate">true = Inhalt war schon vorhanden, es wurde nichts analysiert.</param>
/// <param name="Result">Analyseergebnis (Laufzeit, Modus, Hinweis); null bei Duplikat.</param>
/// <param name="Findings">Gespeicherte Auffälligkeiten; leer bei Duplikat.</param>
public record IngestOutcome(
    LogFileEntity LogFile,
    bool IsDuplicate,
    AnalysisResult? Result,
    List<FindingEntity> Findings);

/// <summary>
/// Ablauf "Log speichern → analysieren → Findings ersetzen" an einer Stelle,
/// damit Log-Analyse-Seite und Dashboard dasselbe Verhalten haben.
/// </summary>
public class LogIngestService(
    LogFileRepository logFiles,
    FindingRepository findings,
    LogAnalyzer analyzer,
    LlamaSettings settings)
{
    /// <summary>
    /// Speichert das Log und analysiert es. Ist derselbe Inhalt schon gespeichert,
    /// wird nichts analysiert (IsDuplicate = true) – die Oberfläche fragt dann nach.
    /// </summary>
    public async Task<IngestOutcome> ImportAndAnalyzeAsync(string content, LogSource source, string sourceName,
        int? machineId = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("Das Log ist leer.");

        var import = await logFiles.ImportAsync(content, source, sourceName, machineId, ct);
        if (import.IsDuplicate)
            return new IngestOutcome(import.LogFile, true, null, new List<FindingEntity>());

        return await AnalyzeFileAsync(import.LogFile, ct);
    }

    /// <summary>Analysiert eine bereits gespeicherte Datei erneut; alte Findings werden ersetzt.</summary>
    public async Task<IngestOutcome> ReanalyzeAsync(long logFileId, CancellationToken ct = default)
    {
        var file = await logFiles.GetAsync(logFileId, ct)
                   ?? throw new InvalidOperationException(
                       "Die Logdatei existiert nicht mehr (evtl. durch die Aufbewahrungsfrist gelöscht).");
        return await AnalyzeFileAsync(file, ct);
    }

    private async Task<IngestOutcome> AnalyzeFileAsync(LogFileEntity file, CancellationToken ct)
    {
        var result = await analyzer.AnalyzeAsync(file.Content, file.SourceName, ct);
        var saved = await findings.ReplaceForLogFileAsync(
            file.Id, result, settings.Model, TestCaseService.Basis, ct);
        return new IngestOutcome(file, false, result, saved);
    }
}
