namespace NetAdminKI.Data.Entities;

/// <summary>
/// Tabelle "log_files": die originale Logdatei als Ganzes.
/// Wird nach Ablauf der Aufbewahrungsfrist gelöscht, die Auffälligkeiten bleiben erhalten.
/// </summary>
public class LogFileEntity
{
    public long Id { get; set; }

    public int? MachineId { get; set; }
    public MachineEntity? Machine { get; set; }

    public LogSource Source { get; set; }

    /// <summary>Dateiname, Maschinenname oder "Manuelle Eingabe".</summary>
    public string SourceName { get; set; } = "";

    /// <summary>Originalinhalt (nicht anonymisiert).</summary>
    public string Content { get; set; } = "";

    /// <summary>SHA-256 des Inhalts (hex, 64 Zeichen) – erkennt doppelte Importe.</summary>
    public string ContentHash { get; set; } = "";

    public int LineCount { get; set; }
    public long SizeBytes { get; set; }
    public DateTime ImportedAt { get; set; }
    public DateTime? LastAnalyzedAt { get; set; }

    public List<FindingEntity> Findings { get; set; } = new();
}
