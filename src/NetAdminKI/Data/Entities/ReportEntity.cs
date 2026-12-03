namespace NetAdminKI.Data.Entities;

/// <summary>
/// Tabelle "reports": vollständige Momentaufnahme. Hängt nicht an den Findings,
/// damit ein Bericht unverändert bleibt, wenn Findings später ersetzt werden.
/// </summary>
public class ReportEntity
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public ReportTrigger Trigger { get; set; }
    public DateTime PeriodFrom { get; set; }
    public DateTime PeriodTo { get; set; }
    public bool UsedAi { get; set; }
    public string? ModelName { get; set; }
    public string Markdown { get; set; } = "";

    // Kennzahlen zum Zeitpunkt der Erstellung
    public int MachinesTotal { get; set; }
    public int MachinesOnline { get; set; }
    public int OpenFindings { get; set; }
    public int CriticalFindings { get; set; }
}
