using NetAdminKI.Models;

namespace NetAdminKI.Data.Entities;

/// <summary>
/// Tabelle "findings": erkannte Auffälligkeit inkl. betroffener Logzeilen und Analysedaten.
/// Bei erneuter Analyse derselben Datei werden die alten Einträge ersetzt.
/// </summary>
public class FindingEntity
{
    public long Id { get; set; }

    /// <summary>Wird NULL, wenn die Logdatei durch die Aufbewahrungsfrist gelöscht wurde.</summary>
    public long? LogFileId { get; set; }
    public LogFileEntity? LogFile { get; set; }

    public int? MachineId { get; set; }
    public MachineEntity? Machine { get; set; }

    /// <summary>Kopie des Quellnamens, damit er auch nach dem Löschen der Datei sichtbar bleibt.</summary>
    public string SourceName { get; set; } = "";

    public string Category { get; set; } = Categories.Unbekannt;
    public Severity Severity { get; set; }
    public string Title { get; set; } = "";
    public string Explanation { get; set; } = "";
    public List<string> Causes { get; set; } = new();
    public List<string> Steps { get; set; } = new();

    /// <summary>Kopie der betroffenen Logzeilen (bleibt nach Löschung der Datei lesbar).</summary>
    public List<string> LogLines { get; set; } = new();

    public FindingStatus Status { get; set; } = FindingStatus.Offen;
    public DateTime? ResolvedAt { get; set; }

    // --- Analysedaten (ersetzt die frühere Tabelle "analyses") ---
    public DateTime AnalyzedAt { get; set; }
    public AnalysisMode Mode { get; set; }
    public string? ModelName { get; set; }
    public string? ModelVariant { get; set; }
    public long DurationMs { get; set; }
    public string? Note { get; set; }
}
