using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Client für den lokalen llama.cpp-Server ("llama-server").
/// Nutzt die OpenAI-kompatible Schnittstelle /v1/chat/completions.
/// Es werden keine Daten an externe Dienste gesendet – nur an die eingetragene lokale Adresse.
/// </summary>
public class LlamaCppClient
{
    public const string HttpClientName = "llama";

    private readonly IHttpClientFactory _factory;
    private readonly LlamaSettings _settings;
    private readonly ILogger<LlamaCppClient> _log;

    public LlamaCppClient(IHttpClientFactory factory, LlamaSettings settings, ILogger<LlamaCppClient> log)
    {
        _factory = factory;
        _settings = settings;
        _log = log;
    }

    /// <summary>Letzter bekannter Zustand des Basis-Servers (null = noch nicht geprüft).</summary>
    public bool? IsOnline { get; private set; }
    public DateTime? LastCheck { get; private set; }
    public event Action? StatusChanged;

    public async Task<bool> CheckHealthAsync(string? baseUrl = null, CancellationToken ct = default)
    {
        var url = (baseUrl ?? _settings.BaseUrl).TrimEnd('/') + "/health";
        bool ok;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3));
            using var resp = await _factory.CreateClient(HttpClientName).GetAsync(url, cts.Token);
            ok = resp.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or UriFormatException or InvalidOperationException)
        {
            ok = false;
        }

        if (baseUrl is null || baseUrl == _settings.BaseUrl)
        {
            IsOnline = ok;
            LastCheck = DateTime.Now;
            StatusChanged?.Invoke();
        }
        return ok;
    }

    /// <summary>Komplette Antwort (nicht gestreamt), Denkteil von Qwen3 wird entfernt.</summary>
    public async Task<string> CompleteAsync(IEnumerable<ChatMessage> messages, string? baseUrl = null,
        double? temperature = null, CancellationToken ct = default)
    {
        var url = (baseUrl ?? _settings.BaseUrl).TrimEnd('/') + "/v1/chat/completions";
        var payload = BuildPayload(messages, stream: false, temperature);

        using var content = JsonContent.Create(payload, payload.GetType());
        using var resp = await _factory.CreateClient(HttpClientName).PostAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"llama.cpp antwortete mit HTTP {(int)resp.StatusCode}: {Truncate(body, 300)}");

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        return StripThinking(text);
    }

    /// <summary>Gestreamte Antwort (Server-Sent Events) für den Chat-Assistenten.</summary>
    public async IAsyncEnumerable<string> StreamAsync(IEnumerable<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var url = _settings.BaseUrl.TrimEnd('/') + "/v1/chat/completions";
        var payload = BuildPayload(messages, stream: true, null);

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload, payload.GetType())
        };
        using var resp = await _factory.CreateClient(HttpClientName)
            .SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"llama.cpp antwortete mit HTTP {(int)resp.StatusCode}: {Truncate(err, 300)}");
        }

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) yield break;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

            var data = line.Substring(5).Trim();
            if (data == "[DONE]") yield break;

            var chunk = ExtractDelta(data);
            if (!string.IsNullOrEmpty(chunk)) yield return chunk;
        }
    }

    private object BuildPayload(IEnumerable<ChatMessage> messages, bool stream, double? temperature)
    {
        var list = messages.Select(m => new LlamaMessage(m.Role, m.Content)).ToList();

        if (_settings.DisableThinking)
        {
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].role != "user") continue;
                list[i] = list[i] with { content = list[i].content + " /no_think" };
                break;
            }
        }

        return new LlamaRequest(_settings.Model, list, temperature ?? _settings.Temperature, _settings.MaxTokens, stream);
    }

    private static string? ExtractDelta(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0) return null;
            var choice = choices[0];
            if (choice.TryGetProperty("delta", out var delta) &&
                delta.TryGetProperty("content", out var c) &&
                c.ValueKind == JsonValueKind.String)
                return c.GetString();
        }
        catch (JsonException) { }
        return null;
    }

    private static readonly Regex ThinkBlock = new(@"<think>[\s\S]*?</think>", RegexOptions.Compiled);

    /// <summary>Entfernt den &lt;think&gt;-Abschnitt von Qwen3.</summary>
    public static string StripThinking(string text)
    {
        var t = ThinkBlock.Replace(text, "");
        var open = t.IndexOf("<think>", StringComparison.Ordinal);
        if (open >= 0) t = t.Substring(0, open);
        return t.Trim();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "…";

    // JSON-Felder klein geschrieben, wie von der OpenAI-kompatiblen API erwartet.
    private record LlamaMessage(string role, string content);
    private record LlamaRequest(string model, List<LlamaMessage> messages, double temperature, int max_tokens, bool stream);
}
