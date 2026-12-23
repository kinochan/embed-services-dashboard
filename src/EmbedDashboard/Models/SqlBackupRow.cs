namespace EmbedDashboard.Models;

public sealed record SqlBackupRow(
    string Type,
    string Finished,
    string Age,
    string Size,
    string Details);
