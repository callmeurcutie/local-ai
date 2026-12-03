using System.Net.NetworkInformation;
using NetAdminKI.Data;
using NetAdminKI.Data.Repositories;
using NetAdminKI.Models;

namespace NetAdminKI.Services;

/// <summary>
/// Prüft die Erreichbarkeit der aktiven Maschinen aus der Datenbank und liest deren Logdateien.
/// Wird eine Maschine in der Oberfläche geändert, lädt sich die Liste automatisch neu.
/// </summary>
public class MachineMonitor
{
    private readonly MachineRepository _repo;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<MachineMonitor> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private List<MachineStatus> _statuses = new();

    public MachineMonitor(MachineRepository repo, IWebHostEnvironment env, ILogger<MachineMonitor> log)
    {
        _repo = repo;
        _env = env;
        _log = log;
        _repo.Changed += OnMachinesChanged;
    }

    public event Action? Changed;

    /// <summary>Momentaufnahme; die Liste wird bei jeder Aktualisierung komplett ersetzt.</summary>
    public IReadOnlyList<MachineStatus> Statuses => _statuses;

    public DateTime? LastRefresh { get; private set; }

    public MachineStatus? Find(int machineId) => _statuses.FirstOrDefault(s => s.Machine.Id == machineId);

    /// <summary>Lädt die aktiven Maschinen aus der Datenbank und pingt alle an.</summary>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var machines = await _repo.GetAllAsync(includeInactive: false, ct);
            var previous = _statuses.ToDictionary(s => s.Machine.Id);

            // Bisherigen Zustand übernehmen, damit die Anzeige während des Pings nicht springt
            var next = machines.Select(e =>
            {
                var status = new MachineStatus { Machine = e.ToModel() };
                if (previous.TryGetValue(e.Id, out var old))
                {
                    status.Online = old.Online;
                    status.PingMs = old.PingMs;
                    status.LastCheck = old.LastCheck;
                    status.LastError = old.LastError;
                }
                return status;
            }).ToList();

            _statuses = next;
            Changed?.Invoke();

            await Task.WhenAll(next.Select(PingAsync));
            LastRefresh = DateTime.Now;
        }
        finally
        {
            _gate.Release();
        }
        Changed?.Invoke();
    }

    private async void OnMachinesChanged()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Maschinenliste konnte nicht neu geladen werden");
        }
    }

    private static async Task PingAsync(MachineStatus s)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(s.Machine.Host, 1500);
            s.Online = reply.Status == IPStatus.Success;
            s.PingMs = s.Online == true ? reply.RoundtripTime : null;
            s.LastError = s.Online == true ? null : reply.Status.ToString();
        }
        catch (Exception ex)
        {
            s.Online = false;
            s.PingMs = null;
            s.LastError = ex.GetBaseException().Message;
        }
        s.LastCheck = DateTime.Now;
    }

    public string? ResolveLogPath(Machine m) => ResolveLogPath(m.LogPath);

    /// <summary>Voller Pfad, falls die Datei existiert (absolut oder relativ zum Projektordner).</summary>
    public string? ResolveLogPath(string? logPath)
    {
        if (string.IsNullOrWhiteSpace(logPath)) return null;
        var path = Path.IsPathRooted(logPath) ? logPath : Path.Combine(_env.ContentRootPath, logPath);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Liest die letzten Zeilen der Logdatei (auch während sie beschrieben wird).</summary>
    public async Task<string?> ReadLogTailAsync(Machine m, int maxLines = 300, CancellationToken ct = default)
    {
        var path = ResolveLogPath(m);
        if (path is null) return null;

        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs);
        var all = await reader.ReadToEndAsync(ct);
        var lines = all.Replace("\r\n", "\n").Split('\n');
        return string.Join('\n', lines.Skip(Math.Max(0, lines.Length - maxLines))).Trim();
    }
}
