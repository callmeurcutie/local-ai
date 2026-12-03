namespace NetAdminKI.Models;

public enum Severity
{
    Info = 0,
    Warnung = 1,
    Kritisch = 2
}

/// <summary>Einstellungen für den lokalen llama.cpp-Server.</summary>
public class LlamaSettings
{
    /// <summary>Server mit dem unveränderten Basismodell (z. B. Qwen3).</summary>
    public string BaseUrl { get; set; } = "http://127.0.0.1:8080";

    /// <summary>Server mit dem angepassten Modell (z. B. Qwen3 + LoRA aus eigenen Trainingsdaten).</summary>
    public string BaseUrlAngepasst { get; set; } = "http://127.0.0.1:8081";

    public string Model { get; set; } = "qwen3";
    public double Temperature { get; set; } = 0.2;
    public int MaxTokens { get; set; } = 1500;

    /// <summary>false = nur regelbasierte Analyse (Fallback / Vergleichsbasis).</summary>
    public bool UseAi { get; set; } = true;

    /// <summary>Hängt "/no_think" an, damit Qwen3 ohne langen Denkteil antwortet.</summary>
    public bool DisableThinking { get; set; } = true;

    public int TimeoutSeconds { get; set; } = 300;
}

/// <summary>Eine überwachte Maschine (aus der Datenbank; appsettings.json nur als Startwert).</summary>
public class Machine
{
    public int Id { get; set; }
    public bool IsActive { get; set; } = true;
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public string Role { get; set; } = "";

    /// <summary>Pfad zur Logdatei (lokal, eingebundene Freigabe oder relativ zum Projekt).</summary>
    public string LogPath { get; set; } = "";
}

public class MachineStatus
{
    public required Machine Machine { get; init; }
    public bool? Online { get; set; }
    public long? PingMs { get; set; }
    public DateTime? LastCheck { get; set; }
    public string? LastError { get; set; }
}

/// <summary>Eine erkannte Auffälligkeit mit Erklärung und Handlungsempfehlung.</summary>
public class Finding
{
    public string Category { get; set; } = Categories.Unbekannt;
    public Severity Severity { get; set; } = Severity.Info;
    public string Title { get; set; } = "";
    public string Explanation { get; set; } = "";
    public List<string> Causes { get; set; } = new();
    public List<string> Steps { get; set; } = new();
    public List<string> LogLines { get; set; } = new();
}

public class AnalysisResult
{
    public string Source { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public List<Finding> Findings { get; set; } = new();

    /// <summary>true = Ergebnis kommt vom Sprachmodell, false = regelbasiert.</summary>
    public bool UsedAi { get; set; }

    public long DurationMs { get; set; }
    public int LineCount { get; set; }

    /// <summary>Hinweis, falls die KI nicht erreichbar war oder ungültig geantwortet hat.</summary>
    public string? Note { get; set; }

    public Severity? MaxSeverity => Findings.Count == 0 ? null : Findings.Max(f => f.Severity);
}

public class ChatMessage
{
    public ChatMessage() { }
    public ChatMessage(string role, string content) { Role = role; Content = content; }

    public string Role { get; set; } = "user";
    public string Content { get; set; } = "";
    public bool IsError { get; set; }
}

public class TestCase
{
    public int Id { get; set; }
    public string Log { get; set; } = "";
    public string Expected { get; set; } = "";
}

public class TestResult
{
    public required TestCase Case { get; init; }
    public string Predicted { get; set; } = Categories.Unbekannt;
    public long Millis { get; set; }
    public string? Error { get; set; }
    public bool Correct => Predicted == Case.Expected;
}

public class TestRun
{
    public string Variant { get; set; } = "";
    public string Mode { get; set; } = "";
    public DateTime Started { get; set; }
    public List<TestResult> Results { get; set; } = new();

    public int CorrectCount => Results.Count(r => r.Correct);
    public double Accuracy => Results.Count == 0 ? 0 : CorrectCount * 100.0 / Results.Count;
    public double AvgMillis => Results.Count == 0 ? 0 : Results.Average(r => r.Millis);

    public TestResult? For(int caseId) => Results.FirstOrDefault(r => r.Case.Id == caseId);
}
