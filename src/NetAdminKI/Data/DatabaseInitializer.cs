using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Repositories;
using NetAdminKI.Models;
using Npgsql;

namespace NetAdminKI.Data;

public static class DatabaseInitializer
{
    /// <summary>Spielt Migrationen ein (wartet ggf. auf den Docker-Container) und legt Startdaten an.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger("Datenbank");
        var factory = services.GetRequiredService<IDbContextFactory<AppDbContext>>();

        const int maxAttempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = await factory.CreateDbContextAsync(ct);
                await db.Database.MigrateAsync(ct);
                log.LogInformation("Datenbank ist bereit.");
                break;
            }
            catch (NpgsqlException ex) when (attempt < maxAttempts)
            {
                log.LogWarning("Datenbank noch nicht erreichbar (Versuch {Attempt}/{Max}): {Message}",
                    attempt, maxAttempts, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }

        // Maschinen aus appsettings.json einmalig übernehmen
        var configured = services.GetRequiredService<List<Machine>>();
        await services.GetRequiredService<MachineRepository>().SeedIfEmptyAsync(configured, ct);
    }
}
