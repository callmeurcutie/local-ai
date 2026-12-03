namespace NetAdminKI.Data.Entities;

/// <summary>Tabelle "machines": überwachte Maschinen, in der Oberfläche pflegbar.</summary>
public class MachineEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public string Role { get; set; } = "";
    public string? LogPath { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<LogFileEntity> LogFiles { get; set; } = new();
}
