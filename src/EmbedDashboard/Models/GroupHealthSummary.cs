namespace EmbedDashboard.Models;

public sealed record GroupHealthSummary(
    string Group,
    int Running,
    int Total)
{
    public string Status => $"{Running} / {Total} running";
}
