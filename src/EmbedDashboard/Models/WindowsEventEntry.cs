namespace EmbedDashboard.Models;

public sealed record WindowsEventEntry(
    DateTime Time,
    string Level,
    int EventId,
    string Source,
    string Service,
    string Message);
