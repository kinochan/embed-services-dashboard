namespace EmbedDashboard.Models;

public sealed record SqlMaintenanceResult(
    string BackupPath,
    string LogicalLogName,
    int ShrinkTargetMb,
    int GrowthMb,
    double SizeMb,
    bool ShrinkTargetReached,
    string LogReuseWait);
