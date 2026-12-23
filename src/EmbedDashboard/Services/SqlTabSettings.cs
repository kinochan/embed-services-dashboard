namespace EmbedDashboard.Services;

public sealed class SqlTabSettings
{
    public string Server { get; set; } = "localhost";
    public SqlMaintenanceSettings Maintenance { get; set; } = new();
}

public sealed class SqlMaintenanceSettings
{
    public string LogicalLogName { get; set; } = "ECS7_log";
    public int ShrinkTargetMb { get; set; } = 150;
    public int GrowthMb { get; set; } = 64;
    public int MaxSizeMb { get; set; } = 10240;
    public string BackupDirectory { get; set; } = @"E:\SQL\BACKUP";
}
