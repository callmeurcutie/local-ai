using System.Diagnostics;
using System.Text.Json;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Führt die vorbereiteten Testfälle (TestData/testfaelle.json) aus und misst die Trefferquote.
/// Projektziel: mindestens 80 % korrekt kategorisiert.
/// </summary>
public class TestCaseService
{
    public const string Basis = "Basis";
    public const string Angepasst = "Angepasst";
    public const double TargetAccuracy = 80.0;

    private readonly LogAnalyzer _analyzer;
    private readonly LlamaSettings _settings;
    private readonly Dictionary<string, TestRun> _lastRuns = new();

    public TestCaseService(IWebHostEnvironment env, LogAnalyzer analyzer, LlamaSettings settings, ILogger<TestCaseService> log)
    {
        _analyzer = analyzer;
        _settings = settings;

        var path = Path.Combine(env.ContentRootPath, "TestData", "testfaelle.json");
        try
        {
            Cases = JsonSerializer.Deserialize<List<TestCase>>(File.ReadAllText(path),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<TestCase>();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Testfälle konnten nicht geladen werden: {Path}", path);
            Cases = new List<TestCase>();
        }
    }

    public IReadOnlyList<TestCase> Cases { get; }

    public TestRun? LastRun(string variant) => _lastRuns.TryGetValue(variant, out var r) ? r : null;

    public async Task<TestRun> RunAsync(string variant, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var url = variant == Angepasst ? _settings.BaseUrlAngepasst : _settings.BaseUrl;
        var run = new TestRun
        {
            Variant = variant,
            Mode = _settings.UseAi ? $"KI über {url}" : "Regelbasiert (KI deaktiviert)",
            Started = DateTime.Now
        };

        var done = 0;
        foreach (var tc in Cases)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            var result = new TestResult { Case = tc };
            try
            {
                result.Predicted = await _analyzer.ClassifyAsync(tc.Log, url, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Predicted = Categories.Unbekannt;
                result.Error = ex.Message;
            }
            result.Millis = sw.ElapsedMilliseconds;
            run.Results.Add(result);
            progress?.Report(++done);
        }

        _lastRuns[variant] = run;
        return run;
    }
}
