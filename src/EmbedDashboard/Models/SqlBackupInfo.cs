namespace EmbedDashboard.Models;

public sealed record SqlBackupInfo(
    DateTime Finished,
    double SizeMb,
    bool CopyOnly,
    string Device,
    int DeviceType);
