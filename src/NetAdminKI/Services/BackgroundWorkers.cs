using NetAdminKI.Data.Entities;

namespace NetAdminKI.Services;

/// <summary>Prüft jede Minute Maschinen und den llama.cpp-Server.</summary>
public class MonitorWorker : BackgroundService
{
    private readonly MachineMonitor _monitor;
    private readonly LlamaCppClient _llama;
    private readonly ILogger<MonitorWorker> _log;

    public MonitorWorker(MachineMonitor monitor, LlamaCppClient llama, ILogger<MonitorWorker> log)
    {
        _monitor = monitor;
        _llama = llama;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            do
            {
                try
                {
                    await _monitor.RefreshAsync(stoppingToken);
                    await _llama.CheckHealthAsync(ct: stoppingToken);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { _log.LogWarning(ex, "Überwachung fehlgeschlagen"); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }
}

/// <summary>Erstellt Statusberichte im eingestellten Intervall.</summary>
public class ReportScheduler : BackgroundService
{
    private readonly ReportService _reports;
    private readonly MachineMonitor _monitor;
    private readonly ILogger<ReportScheduler> _log;

    public ReportScheduler(ReportService reports, MachineMonitor monitor, ILogger<ReportScheduler> log)
    {
        _reports = reports;
        _monitor = monitor;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    if (!await _reports.IsDueAsync(DateTime.UtcNow, stoppingToken)) continue;
                    await _monitor.RefreshAsync(stoppingToken);
                    await _reports.GenerateAsync(ReportTrigger.Automatisch, stoppingToken);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { _log.LogWarning(ex, "Automatischer Bericht fehlgeschlagen"); }
            }
        }
        catch (OperationCanceledException) { }
    }
}
