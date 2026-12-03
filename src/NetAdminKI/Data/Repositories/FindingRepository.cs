using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;
using NetAdminKI.Models;

namespace NetAdminKI.Data.Repositories;

public class FindingRepository(IDbContextFactory<AppDbContext> factory)
{
    /// <summary>Wird nach jeder Änderung ausgelöst, damit offene Seiten neu laden.</summary>
    public event Action? Changed;

    /// <summary>
    /// Ersetzt alle Findings einer Logdatei durch das neue Analyseergebnis (in einer Transaktion).
    /// Stammt die Datei aus dem automatischen Auslesen einer Maschine, werden zusätzlich die noch
    /// offenen Findings früherer Auslesungen derselben Maschine ersetzt – das Log wächst ja weiter,
    /// sonst würden dieselben Probleme bei jedem Auslesen doppelt erscheinen.
    /// </summary>
    public async Task<List<FindingEntity>> ReplaceForLogFileAsync(long logFileId, AnalysisResult result,
        string? modelName, string? modelVariant, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var file = await db.LogFiles.FirstOrDefaultAsync(f => f.Id == logFileId, ct)
                   ?? throw new InvalidOperationException(
                       "Die Logdatei existiert nicht mehr (evtl. durch die Aufbewahrungsfrist gelöscht).");

        await db.Findings.Where(f => f.LogFileId == logFileId).ExecuteDeleteAsync(ct);

        if (file.Source == LogSource.Maschine && file.MachineId is { } machineId)
        {
            await db.Findings
                .Where(f => f.MachineId == machineId
                            && f.Status == FindingStatus.Offen
                            && f.LogFile != null
                            && f.LogFile.Source == LogSource.Maschine)
                .ExecuteDeleteAsync(ct);
        }

        var now = DateTime.UtcNow;
        var entities = result.Findings
            .Select(f => f.ToEntity(file, result, modelName, modelVariant, now))
            .ToList();

        db.Findings.AddRange(entities);
        file.LastAnalyzedAt = now;

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        Changed?.Invoke();
        return SortBySeverity(entities);
    }

    public async Task<List<FindingEntity>> GetForLogFileAsync(long logFileId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var list = await db.Findings.AsNoTracking()
            .Where(f => f.LogFileId == logFileId)
            .ToListAsync(ct);
        return SortBySeverity(list);
    }

    /// <summary>Alle offenen Auffälligkeiten, optional nur einer Maschine.</summary>
    public async Task<List<FindingEntity>> GetOpenAsync(int? machineId = null, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Findings.AsNoTracking().Where(f => f.Status == FindingStatus.Offen);
        if (machineId is not null) query = query.Where(f => f.MachineId == machineId);
        return SortBySeverity(await query.ToListAsync(ct));
    }

    /// <summary>Anzahl offener Auffälligkeiten je Kategorie (für die Balken im Dashboard).</summary>
    public async Task<Dictionary<string, int>> CountOpenByCategoryAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Findings.AsNoTracking()
            .Where(f => f.Status == FindingStatus.Offen)
            .GroupBy(f => f.Category)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    }

    public async Task<bool> SetStatusAsync(long findingId, FindingStatus status, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        DateTime? resolvedAt = status == FindingStatus.Erledigt ? DateTime.UtcNow : null;
        var rows = await db.Findings
            .Where(f => f.Id == findingId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(f => f.Status, status)
                .SetProperty(f => f.ResolvedAt, resolvedAt), ct);
        if (rows > 0) Changed?.Invoke();
        return rows > 0;
    }

    // Schweregrad ist als Text gespeichert -> Sortierung nach Wichtigkeit im Speicher.
    private static List<FindingEntity> SortBySeverity(List<FindingEntity> list) =>
        list.OrderByDescending(f => f.Severity).ThenByDescending(f => f.AnalyzedAt).ToList();
}
