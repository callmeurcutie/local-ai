namespace NetAdminKI.Models;

/// <summary>
/// Die festen Fehlerkategorien (Projektziel: mindestens vier).
/// </summary>
public static class Categories
{
    public const string Netzwerk   = "Netzwerk/Konnektivität";
    public const string DnsDhcp    = "DNS/DHCP";
    public const string Sicherheit = "Sicherheit/Authentifizierung";
    public const string Speicher   = "Speicher/Fileserver";
    public const string Hardware   = "Hardware/Ressourcen";
    public const string Dienste    = "Dienste/Anwendungen";
    public const string Unbekannt  = "Unbekannt";

    public static readonly string[] All =
    {
        Netzwerk, DnsDhcp, Sicherheit, Speicher, Hardware, Dienste
    };

    /// <summary>CSS-Klasse für die Farbmarkierung einer Kategorie.</summary>
    public static string CssClass(string category)
    {
        var i = Array.IndexOf(All, category);
        return i < 0 ? "cat-x" : $"cat-{i}";
    }

    /// <summary>
    /// Ordnet eine (evtl. ungenaue) Kategorieangabe des Modells einer festen Kategorie zu.
    /// </summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Unbekannt;
        var r = raw.Trim().ToLowerInvariant();

        foreach (var c in All)
            if (r.Contains(c.ToLowerInvariant())) return c;

        if (r.Contains("dns") || r.Contains("dhcp") || r.Contains("namensauf")) return DnsDhcp;
        if (r.Contains("sicher") || r.Contains("auth") || r.Contains("security") || r.Contains("login")) return Sicherheit;
        if (r.Contains("speicher") || r.Contains("file") || r.Contains("storage") || r.Contains("datei")) return Speicher;
        if (r.Contains("hardware") || r.Contains("ressource") || r.Contains("resource")) return Hardware;
        if (r.Contains("netz") || r.Contains("konnekt") || r.Contains("network") || r.Contains("verbindung")) return Netzwerk;
        if (r.Contains("dienst") || r.Contains("anwendung") || r.Contains("service") || r.Contains("applikation")) return Dienste;

        return Unbekannt;
    }
}
