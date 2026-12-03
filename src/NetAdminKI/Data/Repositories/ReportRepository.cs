using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;

namespace NetAdminKI.Data.Repositories;

public class ReportRepository(IDbContextFactory<AppDbContext> factory)
{
    public event Action? Changed;

    public async Task<ReportEntity> AddAsync(ReportEntity report, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        report.Id = 0;
        if (report.CreatedAt == default) report.CreatedAt = DateTime.UtcNow;
        db.Reports.Add(report);
        await db.SaveChangesAsync(ct);
        Changed?.Invoke();
        return report;
    }

    public async Task<List<ReportEntity>> ListAsync(int take = 50, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Reports.AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<ReportEntity?> GetAsync(long id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Reports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    /// <summary>Zeitpunkt des letzten Berichts (optional nur automatische).</summary>
    public async Task<DateTime?> GetLastCreatedAtAsync(bool onlyAutomatic = false, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Reports.AsNoTracking();
        if (onlyAutomatic) query = query.Where(r => r.Trigger == ReportTrigger.Automatisch);
        return await query.MaxAsync(r => (DateTime?)r.CreatedAt, ct);
    }
}
