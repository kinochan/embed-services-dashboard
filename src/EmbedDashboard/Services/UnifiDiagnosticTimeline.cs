namespace EmbedDashboard.Services;

public static class UnifiDiagnosticTimeline
{
    public static string Format(UnifiLogEvent selected, IEnumerable<UnifiLogEvent> cefEvents,
        IEnumerable<UnifiApLogEvent> apEvents, string accessPointIp)
    {
        var mac = UnifiEventParser.NormalizeMac(selected.ClientMac);
        if (mac.Length == 0)
            return "Diagnostic timeline unavailable: the selected event has no valid client MAC.";

        var start = selected.EffectiveAt.AddMinutes(-2);
        var end = selected.EffectiveAt.AddMinutes(2);
        var clientEvents = cefEvents.Where(item =>
            UnifiEventParser.NormalizeMac(item.ClientMac) == mac).ToArray();
        var lines = new List<string> { "Diagnostic timeline (two minutes around selected event):" };
        if (accessPointIp.Length == 0)
            lines.Add("AP identity is missing or ambiguous; AP log correlation is unavailable.");
        else
            lines.Add("AP identity uses an unverified listed IP or name. AP timestamps use the configured timezone; year may be inferred. AP-wide entries are context, not proof of client cause.");

        var timeline = clientEvents.Where(item => item.EffectiveAt >= start && item.EffectiveAt <= end)
            .Select(item => (Time: item.EffectiveAt,
                Text: $"CEF ({item.TimeSource}): {item.Name}; AP: {item.AccessPoint}; reason: {item.Reason}; {item.Message}"))
            .Concat(apEvents.Where(item => accessPointIp.Length > 0 &&
                    item.AccessPointIp.Equals(accessPointIp, StringComparison.OrdinalIgnoreCase) &&
                    item.EventAt >= start && item.EventAt <= end &&
                    (item.ClientMac == mac || item.ClientMac.Length == 0))
                .Select(item => (Time: item.EventAt,
                    Text: $"AP {item.Source} ({(item.ClientMac.Length == 0 ? "AP-wide context" : "client")}): {item.RawLine}")))
            .OrderBy(item => item.Time).ToArray();
        foreach (var item in timeline.Take(500))
            lines.Add($"{item.Time.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  {item.Text}");
        if (timeline.Length > 500)
            lines.Add($"Timeline truncated: {timeline.Length - 500} additional entries.");

        if (selected.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase))
        {
            var next = clientEvents.Where(item => item.EffectiveAt > selected.EffectiveAt &&
                    item.EffectiveAt <= selected.EffectiveAt.AddMinutes(10) &&
                    (item.Name.Equals("WiFi Client Connected", StringComparison.OrdinalIgnoreCase) ||
                     item.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase)))
                .OrderBy(item => item.EffectiveAt).FirstOrDefault();
            if (next is not null && next.Name.Equals("WiFi Client Connected", StringComparison.OrdinalIgnoreCase))
                lines.Add($"Observed CEF disconnect-to-connect interval: {(next.EffectiveAt - selected.EffectiveAt).TotalSeconds:0.###} seconds " +
                          $"({selected.TimeSource}; {next.TimeSource}). This is not a measured outage.");
            else
                lines.Add("Reconnection interval unavailable from retained CEF events.");
        }
        lines.Add("These are observed log entries, not a confirmed root cause. Collection can be incomplete.");
        return string.Join(Environment.NewLine, lines);
    }
}
