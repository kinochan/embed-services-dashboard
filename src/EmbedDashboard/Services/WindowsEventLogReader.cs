using System.Diagnostics.Eventing.Reader;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class WindowsEventLogReader
{
    private const int MaxEvents = 200;
    private const string Query =
        "*[System[Provider[@Name='Service Control Manager'] and TimeCreated[timediff(@SystemTime) <= 259200000]]]";

    public IReadOnlyList<WindowsEventEntry> ReadRecentServiceEvents()
    {
        var eventQuery = new EventLogQuery("System", PathType.LogName, Query)
        {
            ReverseDirection = true
        };
        using var reader = new EventLogReader(eventQuery);

        var entries = new List<WindowsEventEntry>(MaxEvents);
        EventRecord? record;
        while (entries.Count < MaxEvents && (record = reader.ReadEvent()) is not null)
        {
            using (record)
            {
                var service = record.Properties.FirstOrDefault()?.Value?.ToString() ?? string.Empty;
                var message = record.FormatDescription() ?? string.Empty;
                var definition = ServiceCatalog.All.FirstOrDefault(candidate =>
                    MatchesService(candidate, service, message));
                if (definition is null || record.TimeCreated is not DateTime time)
                {
                    continue;
                }

                entries.Add(new WindowsEventEntry(
                    time,
                    GetLevel(record.Level),
                    record.Id,
                    record.ProviderName ?? "Service Control Manager",
                    definition.DisplayName,
                    string.Join(" ", message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
            }
        }

        return entries;
    }

    private static bool MatchesService(ServiceDefinition definition, string service, string message) =>
        string.Equals(service, definition.Name, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(service, definition.DisplayName, StringComparison.OrdinalIgnoreCase) ||
        message.Contains(definition.Name, StringComparison.OrdinalIgnoreCase) ||
        message.Contains(definition.DisplayName, StringComparison.OrdinalIgnoreCase);

    private static string GetLevel(byte? level) =>
        level switch
        {
            1 => "Critical",
            2 => "Error",
            3 => "Warning",
            4 => "Information",
            _ => "Other"
        };
}
