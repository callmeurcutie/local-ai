using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NetAdminKI.Data;

/// <summary>Wird nur vom Werkzeug "dotnet ef" beim Erzeugen von Migrationen verwendet.</summary>
public class AppDbContextDesignFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // Für "migrations add" wird keine Verbindung benötigt, für "database update" schon.
        var cs = Environment.GetEnvironmentVariable("NETADMIN_DB")
                 ?? "Host=localhost;Port=5432;Database=netadminki;Username=netadmin;Password=FES=root!1";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(cs)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AppDbContext(options);
    }
}
