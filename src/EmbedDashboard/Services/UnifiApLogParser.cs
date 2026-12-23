using System.Globalization;
using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public sealed record UnifiApLogEvent(
    DateTimeOffset EventAt, DateTimeOffset CollectedAt, string AccessPointIp,
    string AccessPointName, string ClientMac, string Source, string RawLine);

public static partial class UnifiApLogParser
{
    [GeneratedRegex(@"^(?<time>\w{3}\s+\w{3}\s+\d{1,2}\s+\d{2}:\d{2}:\d{2}\s+\d{4})\s+")]
    private static partial Regex FullTimestamp();

    [GeneratedRegex(@"^(?<time>\w{3}\s+\d{1,2}\s+\d{2}:\d{2}:\d{2})\s+")]
    private static partial Regex ShortTimestamp();

    [GeneratedRegex(@"(?<![0-9a-f])(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![0-9a-f])", RegexOptions.IgnoreCase)]
    private static partial Regex MacAddress();

    [GeneratedRegex(@"\b(hostapd|stahtd|kernel)(?:\[\d+\])?:", RegexOptions.IgnoreCase)]
    private static partial Regex ProcessName();

    public static bool TryParse(string line, string apIp, string apName, DateTimeOffset collectedAt,
        TimeZoneInfo timezone, out UnifiApLogEvent? result)
    {
        result = null;
        var process = ProcessName().Match(line);
        if (line.Length > 8192 || !process.Success)
            return false;
        var source = process.Groups[1].Value.ToLowerInvariant();
        var full = FullTimestamp().Match(line);
        var shortTime = ShortTimestamp().Match(line);
        DateTimeOffset eventAt;
        if (full.Success)
        {
            if (!DateTime.TryParseExact(Regex.Replace(full.Groups["time"].Value, @"\s+", " "),
                    "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var local))
                return false;
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (timezone.IsInvalidTime(local) || timezone.IsAmbiguousTime(local))
                return false;
            eventAt = new DateTimeOffset(local, timezone.GetUtcOffset(local));
        }
        else if (shortTime.Success)
        {
            if (!UnifiEventParser.TryParseYearlessTime(shortTime.Groups["time"].Value, collectedAt,
                    timezone, out eventAt))
                return false;
        }
        else
            return false;

        if (eventAt > collectedAt.AddMinutes(5))
            return false;
        var macs = MacAddress().Matches(line).Select(match => UnifiEventParser.NormalizeMac(match.Value))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        result = new UnifiApLogEvent(eventAt, collectedAt, apIp, apName,
            macs.Length == 1 ? macs[0] : macs.Length == 0 ? "" : "ambiguous", source, line);
        return true;
    }
}
