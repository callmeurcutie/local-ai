namespace NetAdminKI.Data.Entities;

/// <summary>Woher eine Logdatei stammt.</summary>
public enum LogSource
{
    Upload,
    Eingefuegt,
    Maschine
}

/// <summary>Bearbeitungsstand einer Auffälligkeit.</summary>
public enum FindingStatus
{
    Offen,
    Erledigt
}

/// <summary>Womit die Auffälligkeit erkannt wurde.</summary>
public enum AnalysisMode
{
    Ki,
    Regeln
}

public enum ReportTrigger
{
    Manuell,
    Automatisch
}
