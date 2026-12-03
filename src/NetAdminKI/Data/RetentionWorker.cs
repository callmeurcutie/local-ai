using NetAdminKI.Data.Repositories;

namespace NetAdminKI.Data;

/// <summary>
/// Löscht Rohdateien, die älter als die Aufbewahrungsfrist sind. Läuft beim Start und dann alle 6 Stunden,
/// liest die Frist jedes Mal neu aus der Datenbank (Änderung in der Oberfläche wirkt ohne Neustart).
/// </summary>
public class RetentionWorker(
    LogFileRepository logFiles,
    SettingsRepository settings,
    ILogger<RetentionWorker> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    var days = await settings.GetRetentionDaysAsync(stoppingToken);
                    var cutoff = DateTime.UtcNow.AddDays(-days);
                    var deleted = await logFiles.DeleteOlderThanAsync(cutoff, stoppingToken);
                    if (deleted > 0)
                        log.LogInformation("Aufbewahrungsfrist {Days} Tage: {Count} Logdatei(en) gelöscht.", days, deleted);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "Bereinigung der Logdateien fehlgeschlagen");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { }
    }
}
