using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Analysiert Logs mit dem lokalen Sprachmodell. Fällt automatisch auf die
/// regelbasierte Analyse zurück, wenn die KI nicht erreichbar ist oder ungültig antwortet.
/// </summary>
public class LogAnalyzer
{
    private const int MaxLogChars = 12000;

    private readonly LlamaCppClient _llama;
    private readonly LlamaSettings _settings;
    private readonly RuleBasedClassifier _rules;
    private readonly ILogger<LogAnalyzer> _log;

    public LogAnalyzer(LlamaCppClient llama, LlamaSettings settings, RuleBasedClassifier rules, ILogger<LogAnalyzer> log)
    {
        _llama = llama;
        _settings = settings;
        _rules = rules;
        _log = log;
    }

    private static string CategoryList => string.Join(", ", Categories.All.Select(c => $"\"{c}\""));

    private static string AnalysisPrompt =>
        "Du bist ein erfahrener Netzwerkadministrator und unterstützt IT-Fachkräfte bei der Fehlerdiagnose. " +
        "Analysiere die Logzeilen des Benutzers. Ordne jede Auffälligkeit genau einer dieser Kategorien zu: " +
        CategoryList + ". " +
        "Fasse gleichartige Meldungen zu einem Eintrag zusammen. Erkläre verständlich auf Deutsch. " +
        "Schlage nur Schritte vor, die ein Administrator manuell und nach Prüfung ausführt. " +
        "Antworte AUSSCHLIESSLICH mit einem JSON-Array ohne weiteren Text. Format pro Eintrag: " +
        "{\"kategorie\":\"...\",\"schweregrad\":\"Info|Warnung|Kritisch\",\"titel\":\"kurzer Titel\"," +
        "\"erklaerung\":\"...\",\"ursachen\":[\"...\"],\"schritte\":[\"...\"],\"zeilen\":[\"betroffene Logzeile\"]}. " +
        "Wenn keine Probleme vorliegen, antworte mit [].";

    private static string ClassifyPrompt =>
        "Du klassifizierst einzelne Logmeldungen aus der Netzwerkadministration. " +
        "Antworte nur mit genau einer Kategorie aus dieser Liste und nichts anderem: " + CategoryList + ".";

    public async Task<AnalysisResult> AnalyzeAsync(string logText, string source, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var result = new AnalysisResult
        {
            Source = string.IsNullOrWhiteSpace(source) ? "Manuelle Eingabe" : source.Trim(),
            LineCount = logText.Split('\n').Count(l => !string.IsNullOrWhiteSpace(l))
        };

        if (_settings.UseAi)
        {
            try
            {
                var text = logText.Length > MaxLogChars ? logText[^MaxLogChars..] : logText;
                var answer = await _llama.CompleteAsync(new[]
                {
                    new ChatMessage("system", AnalysisPrompt),
                    new ChatMessage("user", "Logzeilen:\n" + text)
                }, ct: ct);

                result.Findings = ParseFindings(answer);
                result.UsedAi = true;
                if (logText.Length > MaxLogChars)
                    result.Note = $"Log wurde auf die letzten {MaxLogChars} Zeichen gekürzt.";
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "KI-Analyse fehlgeschlagen, nutze Regelanalyse");
                result.Findings = _rules.Analyze(logText);
                result.UsedAi = false;
                result.Note = "KI nicht verfügbar oder ungültige Antwort – regelbasierte Analyse verwendet. (" + ex.Message + ")";
            }
        }
        else
        {
            result.Findings = _rules.Analyze(logText);
        }

        result.DurationMs = sw.ElapsedMilliseconds;
        return result;
    }

    /// <summary>Ordnet eine einzelne Logzeile einer Kategorie zu (für die Testfälle).</summary>
    public async Task<string> ClassifyAsync(string line, string baseUrl, CancellationToken ct = default)
    {
        if (!_settings.UseAi) return _rules.Classify(line).Category;

        var answer = await _llama.CompleteAsync(new[]
        {
            new ChatMessage("system", ClassifyPrompt),
            new ChatMessage("user", line)
        }, baseUrl, temperature: 0, ct: ct);

        return Categories.Normalize(answer);
    }

    private static List<Finding> ParseFindings(string answer)
    {
        var start = answer.IndexOf('[');
        var end = answer.LastIndexOf(']');
        if (start < 0 || end <= start)
            throw new FormatException("Antwort enthält kein JSON-Array.");

        var json = answer.Substring(start, end - start + 1);
        var items = JsonSerializer.Deserialize<List<AiFinding>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        }) ?? new List<AiFinding>();

        return items.Select(i => new Finding
            {
                Category = Categories.Normalize(i.Kategorie),
                Severity = ParseSeverity(i.Schweregrad),
                Title = string.IsNullOrWhiteSpace(i.Titel) ? "Auffälligkeit" : i.Titel.Trim(),
                Explanation = i.Erklaerung?.Trim() ?? "",
                Causes = i.Ursachen ?? new List<string>(),
                Steps = i.Schritte ?? new List<string>(),
                LogLines = i.Zeilen ?? new List<string>()
            })
            .OrderByDescending(f => f.Severity)
            .ToList();
    }

    private static Severity ParseSeverity(string? s)
    {
        var v = (s ?? "").ToLowerInvariant();
        if (v.Contains("krit") || v.Contains("crit") || v.Contains("hoch")) return Severity.Kritisch;
        if (v.Contains("warn") || v.Contains("mittel")) return Severity.Warnung;
        return Severity.Info;
    }

    private class AiFinding
    {
        [JsonPropertyName("kategorie")] public string? Kategorie { get; set; }
        [JsonPropertyName("schweregrad")] public string? Schweregrad { get; set; }
        [JsonPropertyName("titel")] public string? Titel { get; set; }
        [JsonPropertyName("erklaerung")] public string? Erklaerung { get; set; }
        [JsonPropertyName("ursachen")] public List<string>? Ursachen { get; set; }
        [JsonPropertyName("schritte")] public List<string>? Schritte { get; set; }
        [JsonPropertyName("zeilen")] public List<string>? Zeilen { get; set; }
    }
}
