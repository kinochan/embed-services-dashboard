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
        IEnumerable<UnifiApLogEvent> apEvents, string accessPointIp, bool showEventMessages = false,
        IReadOnlyCollection<UnifiManualSwipeResult>? manualSwipeResults = null)
    {
        var mac = UnifiEventParser.NormalizeMac(selected.ClientMac);
        if (mac.Length == 0)
            return "Diagnostic summary unavailable: the selected event has no valid client MAC.";

        var allApEvents = apEvents.ToArray();
        var start = selected.EffectiveAt.AddMinutes(-2);
        var end = selected.EffectiveAt.AddMinutes(2);
        var clientEvents = cefEvents.Where(item =>
            UnifiEventParser.NormalizeMac(item.ClientMac) == mac).ToArray();
        var isDisconnect = IsDisconnect(selected);
        var recovery = isDisconnect
            ? UnifiRecoveryAssessment.Evaluate(selected, clientEvents, allApEvents,
                manualSwipeResults ?? [], DateTimeOffset.Now)
            : null;
        var next = isDisconnect
            ? clientEvents.Where(item => item.EffectiveAt > selected.EffectiveAt &&
                    item.EffectiveAt <= selected.EffectiveAt.AddMinutes(10) &&
                    (IsConnect(item) || IsDisconnect(item)))
                .OrderBy(item => item.EffectiveAt).FirstOrDefault()
            : null;
        var reconnect = next is not null && IsConnect(next) ? next : null;
        if (reconnect is not null && reconnect.EffectiveAt > end)
            end = reconnect.EffectiveAt;
        if (recovery?.LatestApEvidenceAt is { } evidenceAt && evidenceAt > end)
            end = evidenceAt;

        var matchingApEvents = allApEvents.Where(item => item.EventAt >= start && item.EventAt <= end &&
                ((accessPointIp.Length > 0 && item.AccessPointIp.Equals(accessPointIp, StringComparison.OrdinalIgnoreCase) &&
                  (item.ClientMac.Length == 0 || UnifiEventParser.NormalizeMac(item.ClientMac) == mac)) ||
                 (item.EventAt > selected.EffectiveAt && UnifiEventParser.NormalizeMac(item.ClientMac) == mac &&
                  PingMonitorService.IsCanonicalIpv4(item.AccessPointIp))))
            .OrderBy(item => item.EventAt).ToArray();
        var clientApEvents = matchingApEvents.Where(item =>
            UnifiEventParser.NormalizeMac(item.ClientMac) == mac).ToArray();
        var lines = new List<string> { "Diagnostic summary:" };
        if (recovery is not null)
        {
            lines.Add($"Connection recovery: {recovery.Recovery}.");
            lines.Add($"Wi-Fi association: {recovery.Association}.");
            lines.Add($"WPA authentication: {recovery.Authentication}.");
            lines.Add($"EMBED communication: {recovery.EmbedCommunication}.");
            lines.Add("Current AP/client state: unverified.");
        }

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
                reasons.Add($"{ExplainReason(reason.Groups[1].Value, "AP log")} (AP {apEvent.AccessPointIp}) " +
                            $"at {apEvent.EventAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}");
        }
        foreach (var reason in reasons.Distinct().Take(10))
            lines.Add($"Nearby client AP reason: {reason}. Its relation to the selected event is not confirmed.");
        if (reasons.Distinct().Count() > 10)
            lines.Add("Additional nearby client AP reasons may appear in the timeline.");

        var signal = FormatSignal(selected.Signal);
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
                lines.Add("CEF reconnect: not observed within 10 minutes; this does not establish that the reader remained offline.");

            var history = clientEvents.Where(item => IsDisconnect(item) &&
                item.EffectiveAt >= selected.EffectiveAt.AddHours(-24) && item.EffectiveAt <= selected.EffectiveAt).ToArray();
            var recent = history.Count(item => item.EffectiveAt >= selected.EffectiveAt.AddMinutes(-5));
            lines.Add($"History: {history.Length} CEF disconnect event(s) for this MAC in the 24 hours ending at this event; " +
                      $"{recent} in the preceding 5 minutes. Events may be missing or duplicated.");
        }

        var authentication = clientApEvents.Select(item => (Event: item, Match: Regex.Match(item.RawLine,
                @"\bWPA\b.*?\b(?:(pairwise key|4-way|four-way)\s+)?handshake\s+(completed|succeeded|failed)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
            .Where(item => item.Match.Success).ToArray();
        var otherAuthentication = authentication.Where(item =>
            !((item.Match.Groups[1].Value.Equals("pairwise key", StringComparison.OrdinalIgnoreCase) ||
               item.Match.Groups[1].Value.Equals("4-way", StringComparison.OrdinalIgnoreCase) ||
               item.Match.Groups[1].Value.Equals("four-way", StringComparison.OrdinalIgnoreCase)) &&
              (item.Match.Groups[2].Value.Equals("completed", StringComparison.OrdinalIgnoreCase) ||
               item.Match.Groups[2].Value.Equals("succeeded", StringComparison.OrdinalIgnoreCase)))).ToArray();
        if (otherAuthentication.Length > 0)
        {
            foreach (var item in otherAuthentication.Take(10))
            {
                var kind = item.Match.Groups[1].Success ? item.Match.Groups[1].Value + " " : "";
                lines.Add($"Other WPA evidence: WPA {kind}handshake {item.Match.Groups[2].Value} " +
                          $"(AP log, {item.Event.EventAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}).");
            }
            if (otherAuthentication.Length > 10)
                lines.Add($"Other WPA evidence: {otherAuthentication.Length - 10} additional results are in the timeline.");
        }
        lines.Add("Assessment: the logs do not establish the initiator or a confirmed root cause.");

        lines.Add("");
        lines.Add(end > selected.EffectiveAt.AddMinutes(2)
            ? "Timeline (2 minutes before the event through later connection or AP evidence):"
            : "Timeline (2 minutes before and after the event):");
        if (accessPointIp.Length == 0)
            lines.Add("Selected AP could not be matched uniquely; client-matched AP entries remain unverified.");
        else if (matchingApEvents.Length == 0)
            lines.Add("AP logs: none retained for this client or AP in the time window.");
        else
            lines.Add("AP match is unverified; AP times use the configured timezone and may have an inferred year. AP-wide entries are context.");

        var timeline = clientEvents.Where(item => item.EffectiveAt >= start && item.EffectiveAt <= end)
            .Select(item => (Time: item.EffectiveAt,
                Text: FormatTimelineEvent(item, showEventMessages)))
            .Concat(matchingApEvents.Select(item => (Time: item.EventAt,
                Text: $"AP {item.AccessPointIp} {item.Source} ({(item.ClientMac.Length == 0 ? "AP-wide context" : "client")}): {item.RawLine}")))
            .OrderBy(item => item.Time).ToArray();
        foreach (var item in timeline.Take(500))
            lines.Add($"{item.Time.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  {item.Text}");
        if (timeline.Length > 500)
            lines.Add($"Timeline truncated: {timeline.Length - 500} additional entries.");
        lines.Add("Observed events only; not a confirmed root cause. Logs may be incomplete.");
        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatTimelineEvent(UnifiLogEvent item, bool showEventMessages)
    {
        var name = IsDisconnect(item) ? "Disconnected" : IsConnect(item) ? "Connected" : item.Name;
        var parts = new List<string> { $"CEF ({item.TimeSource}) {name}" };
        if (!string.IsNullOrWhiteSpace(item.AccessPoint))
            parts.Add($"AP: {item.AccessPoint}");
        var signal = FormatSignal(item.Signal);
        if (signal.Length > 0)
            parts.Add($"Signal: {signal}");
        if (!string.IsNullOrWhiteSpace(item.Reason))
            parts.Add($"Reason: {item.DisplayReason}");
        if ((showEventMessages || (!IsDisconnect(item) && !IsConnect(item))) &&
            !string.IsNullOrWhiteSpace(item.Message))
            parts.Add($"Details: {item.Message}");
        return string.Join(" | ", parts);
    }

    private static string FormatSignal(string value)
    {
        var signal = value.Trim();
        return int.TryParse(signal, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? signal + " dBm"
            : signal;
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
        var meaning = UnifiEventParser.Get80211ReasonMeaning(code);
        return meaning.Length == 0
            ? $"code {code} ({source}; no explanation available)"
            : $"code {code} ({source}); if this is an IEEE 802.11 reason code: {meaning}";
    }
}
