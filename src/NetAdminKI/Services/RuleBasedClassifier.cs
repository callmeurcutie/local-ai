using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Einfache, regelbasierte Analyse über Schlüsselwörter.
/// Dient als Fallback, wenn llama.cpp nicht erreichbar ist, und als Vergleichsbasis für die Testfälle.
/// </summary>
public class RuleBasedClassifier
{
    private record Rule(string Category, string[] Keywords);

    // Reihenfolge entscheidet bei Punktgleichstand.
    private static readonly Rule[] Rules =
    {
        new(Categories.DnsDhcp, new[] { "dns", "dhcp", "nxdomain", "servfail", "lease", "namensauflösung", "resolv",
            "nameserver", "zone ", "named[", "ptr record" }),
        new(Categories.Sicherheit, new[] { "failed password", "authentication failure", "invalid user", "kerberos", "4625",
            "4740", "access denied", "zugriff verweigert", "brute", "ssh", "login failed", "unauthorized", "certificate",
            "zertifikat", "ssl", "tls", "angemeldet", "gesperrt", "locked out" }),
        new(Categories.Speicher, new[] { "smb", "cifs", "no space", "disk full", "quota", "i/o error", "raid", "smart",
            "share", "nfs", "inode", "read-only", "ext4", "filesystem", "dateisystem", "sector", "speicherplatz", "volume" }),
        new(Categories.Hardware, new[] { "out of memory", "oom", "cpu", "temperature", "temperatur", "fan ", "lüfter",
            "power supply", "netzteil", "thermal", "load average", "memory", "arbeitsspeicher", "ipmi" }),
        new(Categories.Netzwerk, new[] { "link down", "%link", "changed state to down", "timeout", "timed out",
            "unreachable", "nicht erreichbar", "packet loss", "paketverlust", "interface", "spantree", "bpdu", "vlan",
            "arp", "duplex", "crc", "gateway", "ping", "latency", "port " }),
        new(Categories.Dienste, new[] { "service", "dienst", "failed to start", "segfault", "crashed", "systemd",
            "apache", "nginx", "exit-code", "exit code", "restart", "unerwartet beendet", "beendet" }),
    };

    private static readonly string[] ProblemWords =
    {
        "error", "err ", "fail", "fehl", "crit", "warn", "denied", "verweigert", "timeout", "timed out", "down",
        "full", "unreachable", "invalid", "killed", "unexpected", "unerwartet", "lost", "degraded", "refused",
        "expires", "above", "no free", "read-only", "blocked", "bpdu", "packet loss", "beendet", "konnte nicht",
        "nicht erreichbar", "unreadable", "gesperrt", "emerg", "alert", "panic"
    };

    public (string Category, int Score) Classify(string line)
    {
        var l = line.ToLowerInvariant();
        var best = Categories.Unbekannt;
        var bestScore = 0;
        foreach (var rule in Rules)
        {
            var score = rule.Keywords.Count(k => l.Contains(k));
            if (score > bestScore)
            {
                best = rule.Category;
                bestScore = score;
            }
        }
        return (best, bestScore);
    }

    public static bool LooksLikeProblem(string line)
    {
        var l = line.ToLowerInvariant();
        return ProblemWords.Any(l.Contains);
    }

    public static Severity GuessSeverity(string line)
    {
        var l = line.ToLowerInvariant();
        string[] critical = { "crit", "emerg", "alert", "panic", "down", "full", "out of memory", "raid", "failure",
            "lost", "degraded", "read-only", "no free", "unreadable" };
        if (critical.Any(l.Contains)) return Severity.Kritisch;
        string[] warn = { "warn", "fail", "fehl", "timeout", "timed out", "denied", "invalid", "error", "expires", "beendet" };
        return warn.Any(l.Contains) ? Severity.Warnung : Severity.Info;
    }

    public List<Finding> Analyze(string text)
    {
        var groups = new Dictionary<string, List<string>>();

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || !LooksLikeProblem(line)) continue;

            var (cat, _) = Classify(line);
            if (!groups.TryGetValue(cat, out var list)) groups[cat] = list = new List<string>();
            list.Add(line);
        }

        return groups
            .Select(g =>
            {
                var advice = Advice.TryGetValue(g.Key, out var a) ? a : Advice[Categories.Unbekannt];
                return new Finding
                {
                    Category = g.Key,
                    Severity = g.Value.Max(l => GuessSeverity(l)),
                    Title = $"{g.Value.Count} Meldung(en) im Bereich {g.Key}",
                    Explanation = advice.Explanation,
                    Causes = advice.Causes.ToList(),
                    Steps = advice.Steps.ToList(),
                    LogLines = g.Value
                };
            })
            .OrderByDescending(f => f.Severity)
            .ThenByDescending(f => f.LogLines.Count)
            .ToList();
    }

    private record AdviceText(string Explanation, string[] Causes, string[] Steps);

    private static readonly Dictionary<string, AdviceText> Advice = new()
    {
        [Categories.Netzwerk] = new(
            "Es gibt Hinweise auf Verbindungsprobleme: Schnittstellen gehen down, Ziele sind nicht erreichbar oder es tritt Paketverlust auf.",
            new[] { "Defektes oder gelockertes Patchkabel / Port", "Falsche VLAN- oder Duplex-Konfiguration", "Ausfall bzw. Überlastung des Gateways / Uplinks" },
            new[] { "Betroffenen Port und Kabel prüfen (Link-LED, Kabeltester)", "Interface-Status und Fehlerzähler am Switch ansehen (z. B. show interface)", "Erreichbarkeit schrittweise testen: ping Gateway → ping Ziel → traceroute" }),
        [Categories.DnsDhcp] = new(
            "Namensauflösung oder automatische IP-Vergabe funktionieren nicht zuverlässig. Clients finden dadurch Server nicht oder erhalten keine Adresse.",
            new[] { "DHCP-Bereich ausgeschöpft (keine freien Leases)", "DNS-Server nicht erreichbar oder Zone fehlerhaft", "Falscher DNS-Server auf dem Client eingetragen" },
            new[] { "Auslastung des DHCP-Bereichs prüfen und ggf. Lease-Dauer verkürzen oder Bereich erweitern", "Namensauflösung testen: nslookup <name> <dns-server>", "Zonenübertragung und Weiterleitungen am DNS-Server kontrollieren" }),
        [Categories.Sicherheit] = new(
            "Es wurden fehlgeschlagene Anmeldungen, Zugriffsverweigerungen oder Zertifikatsprobleme erkannt. Das kann ein Bedienfehler oder ein Angriffsversuch sein.",
            new[] { "Falsches Passwort / abgelaufenes Konto", "Brute-Force-Versuch von außen", "Zertifikat läuft ab oder ist ungültig" },
            new[] { "Quell-IP und Häufigkeit der Fehlversuche auswerten", "Bei Angriffsverdacht Quelle an der Firewall sperren (z. B. fail2ban) – nach Rücksprache", "Ablaufende Zertifikate rechtzeitig erneuern und Dienst neu laden" }),
        [Categories.Speicher] = new(
            "Der Fileserver bzw. ein Datenträger meldet Probleme: Speicher voll, Lese-/Schreibfehler oder ein degradiertes RAID.",
            new[] { "Volume oder Quota vollständig belegt", "Defekte Festplatte (SMART-Fehler)", "Dateisystemfehler nach Stromausfall" },
            new[] { "Belegung prüfen (df -h bzw. Datenträgerverwaltung) und Platz schaffen", "SMART-Werte auslesen (smartctl -a) und defekte Platte tauschen", "RAID-Status prüfen (cat /proc/mdstat) und Rebuild überwachen; vorher Backup sicherstellen" }),
        [Categories.Hardware] = new(
            "Die Hardware bzw. Systemressourcen sind am Limit: Arbeitsspeicher, CPU-Last, Temperatur oder Stromversorgung.",
            new[] { "Prozess mit zu hohem Speicherverbrauch", "Lüfter defekt oder Serverraum zu warm", "Netzteil oder Stromzufuhr ausgefallen" },
            new[] { "Ressourcenverbrauch prüfen (top/htop bzw. Task-Manager)", "Temperaturen und Lüfter über IPMI/iDRAC kontrollieren", "Redundantes Netzteil und Stromzufuhr prüfen" }),
        [Categories.Dienste] = new(
            "Ein Dienst oder eine Anwendung ist abgestürzt, startet nicht oder wurde unerwartet beendet.",
            new[] { "Fehlerhafte Konfiguration nach einer Änderung", "Abhängiger Dienst oder Port nicht verfügbar", "Fehlende Ressourcen (Speicher, Dateirechte)" },
            new[] { "Status und Details abrufen (systemctl status <dienst> / Ereignisanzeige)", "Konfiguration testen (z. B. apachectl configtest, nginx -t)", "Dienst kontrolliert neu starten und Log beobachten" }),
        [Categories.Unbekannt] = new(
            "Diese Meldungen deuten auf ein Problem hin, konnten aber keiner Kategorie eindeutig zugeordnet werden.",
            new[] { "Unbekannt – genauere Analyse nötig" },
            new[] { "Meldungen im Kontext der umliegenden Logzeilen prüfen", "Analyse mit aktivierter KI wiederholen" }),
    };
}
