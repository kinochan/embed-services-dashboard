namespace EmbedDashboard.Models;

public sealed record SqlFileInfo(
    string FileType,
    string Name,
    string Path,
    double SizeMb,
    double? UsedMb);
