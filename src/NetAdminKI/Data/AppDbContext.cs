using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;
using NetAdminKI.Models;

namespace NetAdminKI.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MachineEntity> Machines => Set<MachineEntity>();
    public DbSet<LogFileEntity> LogFiles => Set<LogFileEntity>();
    public DbSet<FindingEntity> Findings => Set<FindingEntity>();
    public DbSet<ReportEntity> Reports => Set<ReportEntity>();
    public DbSet<AppSettingEntity> AppSettings => Set<AppSettingEntity>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ---------- machines ----------
        b.Entity<MachineEntity>(e =>
        {
            e.ToTable("machines");
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Host).HasMaxLength(255).IsRequired();
            e.Property(x => x.Role).HasMaxLength(100);
            e.Property(x => x.LogPath).HasMaxLength(500);
            e.HasIndex(x => x.Name).IsUnique();
        });

        // ---------- log_files ----------
        b.Entity<LogFileEntity>(e =>
        {
            e.ToTable("log_files");
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.SourceName).HasMaxLength(255).IsRequired();
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
            e.HasIndex(x => x.ContentHash).IsUnique();
            e.HasIndex(x => x.ImportedAt);

            // Maschine gelöscht -> Logdatei bleibt, Verweis wird NULL
            e.HasOne(x => x.Machine)
                .WithMany(m => m.LogFiles)
                .HasForeignKey(x => x.MachineId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // ---------- findings ----------
        var allowedCategories = string.Join(", ",
            Categories.All.Append(Categories.Unbekannt).Select(c => $"'{c}'"));

        b.Entity<FindingEntity>(e =>
        {
            e.ToTable("findings", t =>
            {
                t.HasCheckConstraint("ck_findings_category", $"category IN ({allowedCategories})");
                t.HasCheckConstraint("ck_findings_severity", "severity IN ('Info', 'Warnung', 'Kritisch')");
            });

            e.Property(x => x.SourceName).HasMaxLength(255);
            e.Property(x => x.Category).HasMaxLength(60).IsRequired();
            e.Property(x => x.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.ModelName).HasMaxLength(100);
            e.Property(x => x.ModelVariant).HasMaxLength(50);
            // List<string> wird von Npgsql automatisch als text[] gespeichert.

            // Logdatei gelöscht (Aufbewahrungsfrist) -> Finding bleibt, Verweis wird NULL
            e.HasOne(x => x.LogFile)
                .WithMany(f => f.Findings)
                .HasForeignKey(x => x.LogFileId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasOne(x => x.Machine)
                .WithMany()
                .HasForeignKey(x => x.MachineId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => new { x.Category, x.Status });
            e.HasIndex(x => x.Severity);
            e.HasIndex(x => x.AnalyzedAt);
        });

        // ---------- reports ----------
        b.Entity<ReportEntity>(e =>
        {
            e.ToTable("reports");
            e.Property(x => x.Trigger).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ModelName).HasMaxLength(100);
            e.Property(x => x.Markdown).IsRequired();
            e.HasIndex(x => x.CreatedAt);
        });

        // ---------- app_settings ----------
        b.Entity<AppSettingEntity>(e =>
        {
            e.ToTable("app_settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasMaxLength(1000).IsRequired();

            // Startwerte (feste Zeitangabe, damit die Migration stabil bleibt)
            var seeded = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
            e.HasData(
                new AppSettingEntity { Key = SettingKeys.RetentionDays, Value = SettingKeys.DefaultRetentionDays.ToString(), UpdatedAt = seeded },
                new AppSettingEntity { Key = SettingKeys.ReportInterval, Value = SettingKeys.DefaultReportInterval, UpdatedAt = seeded });
        });
    }
}
