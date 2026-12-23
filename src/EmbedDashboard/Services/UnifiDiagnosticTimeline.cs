using System.Globalization;
using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public static class UnifiDiagnosticTimeline
{
    public static string ResolveAccessPointIp(UnifiLogEvent selected, IEnumerable<(string Ip, string Name)> accessPoints)
    {
        var listed = accessPoints.Where(ap => PingMonitorService.IsCanonicalIpv4(ap.Ip.Trim()))
            .Select(ap => (Ip: ap.Ip.Trim(), ap.Name)).ToArray();
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ap in listed)
        {
            if ((selected.DeviceIp.Length > 0 && ap.Ip.Equals(selected.DeviceIp.Trim(), StringComparison.OrdinalIgnoreCase)) ||
                (selected.AccessPoint.Length > 0 && ap.Name.Equals(selected.AccessPoint, StringComparison.OrdinalIgnoreCase)))
                candidates.Add(ap.Ip);
        }

        foreach (var field in UnifiEventParser.GetReadableCefFields(selected.RawCef).Skip(7))
        {
            if ((field.Key.Equals("UNIFIconnectedToDeviceIp", StringComparison.OrdinalIgnoreCase) ||
                 field.Key.Equals("UNIFIlastConnectedToDeviceIp", StringComparison.OrdinalIgnoreCase)) &&
                PingMonitorService.IsCanonicalIpv4(field.Value))
                candidates.Add(field.Value);
        }
        return candidates.Count == 1 ? candidates.Single() : "";
    }

    public static string Format(UnifiLogEvent selected, IEnumerable<UnifiLogEvent> cefEvents,
        IEnumerable<UnifiApLogEvent> apEvents, string accessPointIp)
    {
        var mac = UnifiEventParser.NormalizeMac(selected.ClientMac);
        if (mac.Length == 0)
            return "Diagnostic summary unavailable: the selected event has no valid client MAC.";

        var start = selected.EffectiveAt.AddMinutes(-2);
        var end = selected.EffectiveAt.AddMinutes(2);
        var clientEvents = cefEvents.Where(item =>
            UnifiEventParser.NormalizeMac(item.ClientMac) == mac).ToArray();
        var isDisconnect = IsDisconnect(selected);
        var next = isDisconnect
            ? clientEvents.Where(item => item.EffectiveAt > selected.EffectiveAt &&
                    item.EffectiveAt <= selected.EffectiveAt.AddMinutes(10) &&
                    (IsConnect(item) || IsDisconnect(item)))
                .OrderBy(item => item.EffectiveAt).FirstOrDefault()
            : null;
        var reconnect = next is not null && IsConnect(next) ? next : null;
        if (reconnect is not null && reconnect.EffectiveAt > end)
            end = reconnect.EffectiveAt;

        var matchingApEvents = apEvents.Where(item => accessPointIp.Length > 0 &&
                item.AccessPointIp.Equals(accessPointIp, StringComparison.OrdinalIgnoreCase) &&
                item.EventAt >= start && item.EventAt <= end &&
                (UnifiEventParser.NormalizeMac(item.ClientMac) == mac || item.ClientMac.Length == 0))
            .OrderBy(item => item.EventAt).ToArray();
        var clientApEvents = matchingApEvents.Where(item =>
            UnifiEventParser.NormalizeMac(item.ClientMac) == mac).ToArray();
        var lines = new List<string> { "Diagnostic summary:" };

        lines.Add(string.IsNullOrWhiteSpace(selected.Reason)
            ? "Disconnect reason: not reported in the selected CEF event."
            : $"Disconnect reason (selected CEF event): {ExplainReason(selected.Reason, "CEF")}");
        var reasons = new List<string>();
        foreach (var apEvent in clientApEvents)
        {
            if (!Regex.IsMatch(apEvent.RawLine, @"\b(?:disassociat\w*|deauth\w*|IEEE 802\.11)\b",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                continue;
            var reason = Regex.Match(apEvent.RawLine, @"\breason(?:_code)?\s*(?:=|:|\s)\s*(\d+)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (reason.Success)
                reasons.Add($"{ExplainReason(reason.Groups[1].Value, "AP log")} " +
                            $"at {apEvent.EventAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}");
        }
        foreach (var reason in reasons.Distinct().Take(10))
            lines.Add($"Nearby client AP reason: {reason}. Its relation to the selected event is not confirmed.");
        if (reasons.Distinct().Count() > 10)
            lines.Add("Additional nearby client AP reasons may appear in the timeline.");

        var signal = selected.Signal.Trim();
        if (int.TryParse(signal, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            signal += " dBm";
        lines.Add($"Signal: {(signal.Length == 0 ? "not reported in the selected CEF event" : signal + " (reported by CEF)")}.");

        if (isDisconnect)
        {
            if (reconnect is not null)
                lines.Add($"Reconnection: next CEF connection appeared {(reconnect.EffectiveAt - selected.EffectiveAt).TotalSeconds:0.###} seconds later, " +
                          $"at {reconnect.EffectiveAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz} " +
                          $"({selected.TimeSource}; {reconnect.TimeSource}; searched up to 10 minutes). " +
                          "This event interval is not a measured outage.");
            else if (next is not null)
                lines.Add("Reconnection: unavailable; another disconnect was recorded before a connection within the next 10 minutes.");
            else
                lines.Add("Reconnection: no matching CEF connection was observed within the next 10 minutes.");

            var history = clientEvents.Where(item => IsDisconnect(item) &&
                item.EffectiveAt >= selected.EffectiveAt.AddHours(-24) && item.EffectiveAt <= selected.EffectiveAt).ToArray();
            var recent = history.Count(item => item.EffectiveAt >= selected.EffectiveAt.AddMinutes(-5));
            lines.Add($"History: {history.Length} CEF disconnect event(s) for this MAC in the 24 hours ending at this event; " +
                      $"{recent} in the preceding 5 minutes. The dashboard warning also requires a unique loaded-reader match and more than 3 in 5 minutes. " +
                      "Counts include this event when retained; missing or duplicate events can affect them.");
        }

        var authentication = clientApEvents.Select(item => (Event: item, Match: Regex.Match(item.RawLine,
                @"\bWPA\b.*?\b(?:(pairwise key|4-way|four-way)\s+)?handshake\s+(completed|succeeded|failed)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .Where(item => item.Match.Success).ToArray();
        if (authentication.Length == 0)
            lines.Add("Authentication: no explicit WPA handshake result found in matching client AP logs.");
        else
        {
            foreach (var item in authentication.Take(10))
            {
                var kind = item.Match.Groups[1].Success ? item.Match.Groups[1].Value + " " : "";
                lines.Add($"Authentication: WPA {kind}handshake {item.Match.Groups[2].Value} " +
                          $"(AP log, {item.Event.EventAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}).");
            }
            if (authentication.Length > 10)
                lines.Add($"Authentication: {authentication.Length - 10} additional results are in the timeline.");
        }
        lines.Add("Assessment: the logs do not establish the initiator or a confirmed root cause.");

        lines.Add("");
        lines.Add(end > selected.EffectiveAt.AddMinutes(2)
            ? "Timeline (2 minutes before the event through the later connection; chronological):"
            : "Timeline (2 minutes before and after the event; chronological):");
        if (accessPointIp.Length == 0)
            lines.Add("AP logs unavailable for correlation: the event's AP could not be matched uniquely. Check the reported AP and loaded access-point list.");
        else if (matchingApEvents.Length == 0)
            lines.Add("No retained AP log entries were found for the matched AP in this timeline. AP collection may be stopped, incomplete, or unavailable.");
        else
            lines.Add("AP identity is an unverified IP/name match. AP timestamps use the configured timezone and may have an inferred year. AP-wide entries are context, not proof of client cause.");

        var timeline = clientEvents.Where(item => item.EffectiveAt >= start && item.EffectiveAt <= end)
            .Select(item => (Time: item.EffectiveAt,
                Text: $"CEF ({item.TimeSource}): {item.Name}; AP: {(item.AccessPoint.Length > 0 ? item.AccessPoint : "not reported")}; " +
                      $"reason: {(item.Reason.Length > 0 ? item.Reason : "not reported")}; {item.Message}"))
            .Concat(matchingApEvents.Select(item => (Time: item.EventAt,
                Text: $"AP {item.Source} ({(item.ClientMac.Length == 0 ? "AP-wide context" : "client")}): {item.RawLine}")))
            .OrderBy(item => item.Time).ToArray();
        foreach (var item in timeline.Take(500))
            lines.Add($"{item.Time.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  {item.Text}");
        if (timeline.Length > 500)
            lines.Add($"Timeline truncated: {timeline.Length - 500} additional entries.");
        lines.Add("These are observed log entries, not a confirmed root cause. Collection can be incomplete.");
        return string.Join(Environment.NewLine, lines);
    }

    private static bool IsDisconnect(UnifiLogEvent item) =>
        item.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase);

    private static bool IsConnect(UnifiLogEvent item) =>
        item.Name.Equals("WiFi Client Connected", StringComparison.OrdinalIgnoreCase);

    private static string ExplainReason(string value, string source)
    {
        var match = Regex.Match(value, @"^\s*(?:code\s*)?(\d+)(?:\b|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var code))
            return $"{value} ({source}; meaning not interpreted)";
        var meaning = code switch
        {
            1 => "unspecified reason",
            2 => "previous authentication is no longer valid",
            3 => "the sending station is leaving or has left the network",
            4 => "disassociated due to inactivity",
            5 => "the access point cannot handle all associated stations",
            8 => "the sending station is leaving or has left the access point's basic service set",
            15 => "four-way handshake timeout",
            16 => "group-key handshake timeout",
            _ => ""
        };
        return meaning.Length == 0
            ? $"code {code} ({source}; no explanation available)"
            : $"code {code} ({source}); if this is an IEEE 802.11 reason code: {meaning}";
    }
}
