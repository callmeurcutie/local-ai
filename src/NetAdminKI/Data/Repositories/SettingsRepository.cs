using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NetAdminKI.Data.Entities;
using NetAdminKI.Services;

namespace NetAdminKI.Data.Repositories;

public class SettingsRepository(IDbContextFactory<AppDbContext> factory)
{
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 3650;

    public event Action? Changed;

    public async Task<int> GetRetentionDaysAsync(CancellationToken ct = default)
    {
        var value = await GetAsync(SettingKeys.RetentionDays, ct);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days > 0
            ? days
            : SettingKeys.DefaultRetentionDays;
    }

    public Task SetRetentionDaysAsync(int days, CancellationToken ct = default)
    {
        if (days is < MinRetentionDays or > MaxRetentionDays)
            throw new ArgumentOutOfRangeException(nameof(days),
                $"Die Aufbewahrungsfrist muss zwischen {MinRetentionDays} und {MaxRetentionDays} Tagen liegen.");
        return SetAsync(SettingKeys.RetentionDays, days.ToString(CultureInfo.InvariantCulture), ct);
    }

    public async Task<string> GetReportIntervalAsync(CancellationToken ct = default)
    {
        var value = await GetAsync(SettingKeys.ReportInterval, ct);
        return value is not null && ReportService.Intervals.Contains(value) ? value : SettingKeys.DefaultReportInterval;
    }

    public Task SetReportIntervalAsync(string interval, CancellationToken ct = default)
    {
        if (!ReportService.Intervals.Contains(interval))
            throw new ArgumentException($"Unbekanntes Intervall: {interval}");
        return SetAsync(SettingKeys.ReportInterval, interval, ct);
    }

    private async Task<string?> GetAsync(string key, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.AppSettings.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
    }

    private async Task SetAsync(string key, string value, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var setting = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
            db.AppSettings.Add(new AppSettingEntity { Key = key, Value = value, UpdatedAt = DateTime.UtcNow });
        else
        {
            setting.Value = value;
            setting.UpdatedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        Changed?.Invoke();
    }
}
