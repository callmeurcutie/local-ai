namespace NetAdminKI.Data.Entities;

/// <summary>Tabelle "app_settings": in der Oberfläche änderbare Werte (Schlüssel/Wert).</summary>
public class AppSettingEntity
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

public static class SettingKeys
{
    public const string RetentionDays = "RetentionDays";
    public const string ReportInterval = "ReportInterval";

    public const int DefaultRetentionDays = 30;
    public const string DefaultReportInterval = "Aus";
}
