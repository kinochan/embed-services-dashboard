namespace EmbedDashboard.Models;

public sealed record HistoryEntry(
    DateTime Time,
    string ServiceName,
    string Group,
    string OldStatus,
    string NewStatus,
    string Note);
