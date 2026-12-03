using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;
using NetAdminKI.Models;
using Npgsql;

namespace NetAdminKI.Data.Repositories;

public class MachineRepository(IDbContextFactory<AppDbContext> factory)
{
    public event Action? Changed;

    public async Task<List<MachineEntity>> GetAllAsync(bool includeInactive = true, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Machines.AsNoTracking();
        if (!includeInactive) query = query.Where(m => m.IsActive);
        return await query.OrderBy(m => m.Name).ToListAsync(ct);
    }

    public async Task<MachineEntity?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Machines.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
    }

    public async Task<MachineEntity> AddAsync(MachineEntity machine, CancellationToken ct = default)
    {
        Validate(machine);
        await using var db = await factory.CreateDbContextAsync(ct);

        machine.Id = 0;
        machine.CreatedAt = machine.UpdatedAt = DateTime.UtcNow;
        db.Machines.Add(machine);
        await SaveAsync(db, machine.Name, ct);
        Changed?.Invoke();
        return machine;
    }

    public async Task UpdateAsync(MachineEntity changed, CancellationToken ct = default)
    {
        Validate(changed);
        await using var db = await factory.CreateDbContextAsync(ct);

        var m = await db.Machines.FirstOrDefaultAsync(x => x.Id == changed.Id, ct)
                ?? throw new InvalidOperationException("Maschine nicht gefunden.");

        m.Name = changed.Name;
        m.Host = changed.Host;
        m.Role = changed.Role;
        m.LogPath = string.IsNullOrWhiteSpace(changed.LogPath) ? null : changed.LogPath.Trim();
        m.IsActive = changed.IsActive;
        m.UpdatedAt = DateTime.UtcNow;

        await SaveAsync(db, m.Name, ct);
        Changed?.Invoke();
    }

    /// <summary>Löscht die Maschine. Logdateien und Findings bleiben erhalten (Verweis -> NULL).</summary>
    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Machines.Where(m => m.Id == id).ExecuteDeleteAsync(ct);
        if (rows > 0) Changed?.Invoke();
        return rows > 0;
    }

    /// <summary>Übernimmt beim ersten Start die Maschinen aus appsettings.json, solange die Tabelle leer ist.</summary>
    public async Task SeedIfEmptyAsync(IEnumerable<Machine> fromConfig, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Machines.AnyAsync(ct)) return;

        var now = DateTime.UtcNow;
        db.Machines.AddRange(fromConfig
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .Select(m => new MachineEntity
            {
                Name = m.Name.Trim(),
                Host = m.Host.Trim(),
                Role = m.Role.Trim(),
                LogPath = string.IsNullOrWhiteSpace(m.LogPath) ? null : m.LogPath.Trim(),
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            }));
        await db.SaveChangesAsync(ct);
    }

    private static void Validate(MachineEntity m)
    {
        if (string.IsNullOrWhiteSpace(m.Name)) throw new ArgumentException("Name darf nicht leer sein.");
        if (string.IsNullOrWhiteSpace(m.Host)) throw new ArgumentException("Host/IP-Adresse darf nicht leer sein.");
        m.Name = m.Name.Trim();
        m.Host = m.Host.Trim();
        m.Role = (m.Role ?? "").Trim();
    }

    private static async Task SaveAsync(AppDbContext db, string name, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new InvalidOperationException($"Eine Maschine mit dem Namen „{name}“ existiert bereits.");
        }
    }
}
