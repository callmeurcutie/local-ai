using NetAdminKI.Data.Entities;
using NetAdminKI.Models;

namespace NetAdminKI.Data;

/// <summary>Umwandlung zwischen Datenbankklassen und den Modellen der Oberfläche.</summary>
public static class EntityMapping
{
    public static Finding ToModel(this FindingEntity e) => new()
    {
        Category = e.Category,
        Severity = e.Severity,
        Title = e.Title,
        Explanation = e.Explanation,
        Causes = e.Causes.ToList(),
        Steps = e.Steps.ToList(),
        LogLines = e.LogLines.ToList()
    };

    public static FindingEntity ToEntity(this Finding f, LogFileEntity file, AnalysisResult result,
        string? modelName, string? modelVariant, DateTime analyzedAtUtc) => new()
    {
        LogFileId = file.Id,
        MachineId = file.MachineId,
        SourceName = file.SourceName,
        Category = Categories.Normalize(f.Category),   // nur erlaubte Werte (Check-Constraint)
        Severity = f.Severity,
        Title = Truncate(string.IsNullOrWhiteSpace(f.Title) ? "Auffälligkeit" : f.Title, 300),
        Explanation = f.Explanation,
        Causes = f.Causes.ToList(),
        Steps = f.Steps.ToList(),
        LogLines = f.LogLines.ToList(),
        Status = FindingStatus.Offen,
        AnalyzedAt = analyzedAtUtc,
        Mode = result.UsedAi ? AnalysisMode.Ki : AnalysisMode.Regeln,
        ModelName = result.UsedAi ? modelName : null,
        ModelVariant = result.UsedAi ? modelVariant : null,
        DurationMs = result.DurationMs,
        Note = result.Note
    };

    public static Machine ToModel(this MachineEntity m) => new()
    {
        Id = m.Id,
        Name = m.Name,
        Host = m.Host,
        Role = m.Role,
        LogPath = m.LogPath ?? "",
        IsActive = m.IsActive
    };

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
