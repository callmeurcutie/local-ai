using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;
using Npgsql;

namespace NetAdminKI.Data.Repositories;

public record ImportResult(bool IsDuplicate, LogFileEntity LogFile);

public record LogFileSummary(
    long Id, string SourceName, LogSource Source, string? MachineName,
    int LineCount, long SizeBytes, DateTime ImportedAt, DateTime? LastAnalyzedAt, int FindingCount);

public class LogFileRepository(IDbContextFactory<AppDbContext> factory)
{
    /// <summary>
    /// Speichert eine Logdatei. Ist derselbe Inhalt schon vorhanden, wird nichts gespeichert
    /// und die vorhandene Datei zurückgegeben (IsDuplicate = true).
    /// </summary>
    public async Task<ImportResult> ImportAsync(string content, LogSource source, string sourceName,
        int? machineId = null, CancellationToken ct = default)
    {
        // PostgreSQL erlaubt keine Null-Zeichen (0x00) in Textspalten.
        var clean = content.Replace("\0", "");
        var hash = ComputeHash(clean);

        await using var db = await factory.CreateDbContextAsync(ct);

        var existing = await db.LogFiles.AsNoTracking().FirstOrDefaultAsync(f => f.ContentHash == hash, ct);
        if (existing is not null) return new ImportResult(true, existing);

        var file = new LogFileEntity
        {
            MachineId = machineId,
            Source = source,
            SourceName = string.IsNullOrWhiteSpace(sourceName) ? "Manuelle Eingabe" : sourceName.Trim(),
            Content = clean,
            ContentHash = hash,
            LineCount = clean.Split('\n').Count(l => !string.IsNullOrWhiteSpace(l)),
            SizeBytes = Encoding.UTF8.GetByteCount(clean),
            ImportedAt = DateTime.UtcNow
        };
        db.LogFiles.Add(file);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Gleicher Inhalt wurde zeitgleich von anderer Stelle importiert.
            var dup = await db.LogFiles.AsNoTracking().FirstAsync(f => f.ContentHash == hash, ct);
            return new ImportResult(true, dup);
        }

        return new ImportResult(false, file);
    }

    public async Task<LogFileEntity?> GetAsync(long id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.LogFiles.AsNoTracking()
            .Include(f => f.Machine)
            .FirstOrDefaultAsync(f => f.Id == id, ct);
    }

    /// <summary>Liste ohne Dateiinhalt (schnell, für Tabellen in der Oberfläche).</summary>
    public async Task<List<LogFileSummary>> ListAsync(int take = 50, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.LogFiles.AsNoTracking()
            .OrderByDescending(f => f.ImportedAt)
            .Take(take)
            .Select(f => new LogFileSummary(
                f.Id, f.SourceName, f.Source,
                f.Machine != null ? f.Machine.Name : null,
                f.LineCount, f.SizeBytes, f.ImportedAt, f.LastAnalyzedAt,
                f.Findings.Count))
            .ToListAsync(ct);
    }

    /// <summary>Löscht Rohdateien, die älter als der Stichtag sind. Findings bleiben (Verweis -> NULL).</summary>
    public async Task<int> DeleteOlderThanAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.LogFiles.Where(f => f.ImportedAt < cutoffUtc).ExecuteDeleteAsync(ct);
    }

    /// <summary>Hash über den Inhalt; Zeilenenden werden vereinheitlicht (Windows/Linux).</summary>
    public static string ComputeHash(string content)
    {
        var normalized = content.Replace("\r\n", "\n");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
