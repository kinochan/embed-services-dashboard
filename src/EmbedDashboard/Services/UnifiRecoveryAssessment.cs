using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public sealed record UnifiManualSwipeResult(
    string ClientMac, DateTimeOffset EventAt, string EventRawCef, DateTimeOffset TestedAt);

public sealed record UnifiRecoveryResult(
    string Recovery, string Association, string Authentication, string EmbedCommunication,
    DateTimeOffset? LatestApEvidenceAt = null);

public static class UnifiRecoveryAssessment
{
    public static bool CanRecordSwipe(UnifiLogEvent selected, DateTimeOffset now) =>
        IsDisconnect(selected) && UnifiEventParser.NormalizeMac(selected.ClientMac).Length > 0 &&
        selected.RawCef.Length > 0 && selected.EffectiveAt <= now;

    public static bool HasInterveningDisconnect(UnifiLogEvent selected, IEnumerable<UnifiLogEvent> cefEvents,
        IEnumerable<UnifiApLogEvent> apEvents, DateTimeOffset until)
    {
        var mac = UnifiEventParser.NormalizeMac(selected.ClientMac);
        return mac.Length > 0 &&
            (cefEvents.Any(item => UnifiEventParser.NormalizeMac(item.ClientMac) == mac && IsDisconnect(item) &&
                item.EffectiveAt > selected.EffectiveAt && item.EffectiveAt <= until) ||
             apEvents.Any(item => UnifiEventParser.NormalizeMac(item.ClientMac) == mac && IsApDisconnect(item) &&
                item.EventAt > selected.EffectiveAt && item.EventAt <= until));
    }

    public static UnifiRecoveryResult Evaluate(UnifiLogEvent selected,
        IEnumerable<UnifiLogEvent> cefEvents, IEnumerable<UnifiApLogEvent> apEvents,
        IEnumerable<UnifiManualSwipeResult> manualResults, DateTimeOffset now)
    {
        var mac = UnifiEventParser.NormalizeMac(selected.ClientMac);
        if (!IsDisconnect(selected) || mac.Length == 0)
            return new("Recovery unverified", "Not available", "Not available", "No manual swipe recorded");

        var clientEvents = cefEvents.Where(item => UnifiEventParser.NormalizeMac(item.ClientMac) == mac &&
            item.EffectiveAt > selected.EffectiveAt && item.EffectiveAt <= now).OrderBy(item => item.EffectiveAt).ToArray();
        var nextDisconnect = clientEvents.FirstOrDefault(IsDisconnect);
        var end = selected.EffectiveAt.AddMinutes(10);
        var clientApEvents = apEvents.Where(item => selected.EventAt.HasValue &&
                UnifiEventParser.NormalizeMac(item.ClientMac) == mac &&
                PingMonitorService.IsCanonicalIpv4(item.AccessPointIp) &&
                item.EventAt > selected.EffectiveAt && item.EventAt <= end && item.EventAt <= now &&
                (nextDisconnect is null || item.EventAt < nextDisconnect.EffectiveAt))
            .OrderBy(item => item.EventAt).ToArray();

        var association = clientApEvents.FirstOrDefault(IsAssociation);
        var handshake = clientApEvents.Where(item => IsWpaComplete(item) || IsWpaFailure(item))
            .OrderBy(item => item.EventAt).ThenBy(item => IsWpaFailure(item)).LastOrDefault();
        DateTimeOffset? recoveredAt = null;
        if (selected.EventAt.HasValue)
        {
            foreach (var group in clientApEvents.GroupBy(item => item.AccessPointIp, StringComparer.OrdinalIgnoreCase))
            {
                var events = group.ToArray();
                foreach (var associated in events.Where(IsAssociation))
                {
                    foreach (var completed in events.Where(item => IsWpaComplete(item) && item.EventAt >= associated.EventAt &&
                                 !events.Any(later => IsApDisconnect(later) &&
                                     later.EventAt >= associated.EventAt && later.EventAt <= item.EventAt)))
                    {
                        if (!recoveredAt.HasValue || completed.EventAt > recoveredAt.Value)
                            recoveredAt = completed.EventAt;
                    }
                }
            }
        }

        var cefConnect = clientEvents.FirstOrDefault(item =>
            item.EffectiveAt <= end && IsConnect(item) &&
            (nextDisconnect is null || item.EffectiveAt < nextDisconnect.EffectiveAt));
        var associationText = association is not null
            ? $"AP association observed at {LocalTime(association.EventAt)} ({association.AccessPointIp})"
            : cefConnect is not null
                ? $"CEF connection observed at {LocalTime(cefConnect.EffectiveAt)} ({cefConnect.TimeSource}); AP association unverified"
                : selected.EventAt.HasValue
                    ? "No association observed within 10 minutes"
                    : "AP correlation unavailable: disconnect uses receipt-time fallback";
        var authenticationText = handshake is not null
            ? $"WPA pairwise handshake {(IsWpaFailure(handshake) ? "failed" : "completed")} at {LocalTime(handshake.EventAt)} ({handshake.AccessPointIp})"
            : selected.EventAt.HasValue
                ? "No completed WPA pairwise handshake observed within 10 minutes"
                : "AP correlation unavailable: disconnect uses receipt-time fallback";

        var manual = manualResults.Where(item => item.ClientMac == mac &&
                item.EventAt == selected.EffectiveAt && item.EventRawCef == selected.RawCef &&
                item.TestedAt >= selected.EffectiveAt && item.TestedAt <= now)
            .MaxBy(item => item.TestedAt);
        var embed = manual is null
            ? "No manual swipe recorded"
            : $"Successful swipe reported manually at {LocalTime(manual.TestedAt)}; not automated monitoring";
        var laterDisconnect = manual is not null &&
            (clientEvents.Any(IsDisconnectAfterTest) || apEvents.Any(item => UnifiEventParser.NormalizeMac(item.ClientMac) == mac &&
                item.EventAt > manual.TestedAt && item.EventAt <= now && (IsApDisconnect(item) || IsWpaFailure(item))));
        var interveningDisconnect = manual is not null &&
            HasInterveningDisconnect(selected, clientEvents, apEvents, manual.TestedAt);
        var disconnectAfterRecovery = recoveredAt.HasValue &&
            (clientEvents.Any(item => IsDisconnect(item) && item.EffectiveAt > recoveredAt.Value) ||
             apEvents.Any(item => UnifiEventParser.NormalizeMac(item.ClientMac) == mac && item.EventAt >= recoveredAt.Value &&
                 item.EventAt <= now && (IsApDisconnect(item) || IsWpaFailure(item))));
        var recovery = manual is not null && !laterDisconnect && !interveningDisconnect
            ? "Operational (manual report; current state unverified)"
            : !interveningDisconnect && recoveredAt.HasValue && !disconnectAfterRecovery
                ? "Recovered (AP log evidence; current state unverified)"
                : "Recovery unverified";
        if (manual is not null && laterDisconnect)
            embed += "; a later disconnect or WPA failure was observed";
        if (manual is not null && interveningDisconnect)
            embed += "; another disconnect was observed before this test";
        var evidenceAt = new[] { association?.EventAt, handshake?.EventAt, recoveredAt }
            .Where(item => item.HasValue).Max();
        return new(recovery, associationText, authenticationText, embed, evidenceAt);

        bool IsDisconnectAfterTest(UnifiLogEvent item) =>
            IsDisconnect(item) && item.EffectiveAt > manual!.TestedAt;
    }

    private static bool IsDisconnect(UnifiLogEvent item) =>
        item.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase);

    private static bool IsConnect(UnifiLogEvent item) =>
        item.Name.Equals("WiFi Client Connected", StringComparison.OrdinalIgnoreCase);

    private static bool IsAssociation(UnifiApLogEvent item) =>
        item.Source.Equals("hostapd", StringComparison.OrdinalIgnoreCase) &&
        Regex.IsMatch(item.RawLine, @"\b(?:AP-STA-CONNECTED|IEEE 802\.11:\s+associated)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsWpaComplete(UnifiApLogEvent item) =>
        item.Source.Equals("hostapd", StringComparison.OrdinalIgnoreCase) &&
        Regex.IsMatch(item.RawLine, @"\bWPA:\s*(?:pairwise key|4-way|four-way)\s+handshake\s+(?:completed|succeeded)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsWpaFailure(UnifiApLogEvent item) =>
        item.Source.Equals("hostapd", StringComparison.OrdinalIgnoreCase) &&
        Regex.IsMatch(item.RawLine, @"\bWPA:\s*(?:pairwise key|4-way|four-way)\s+handshake\s+failed\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsApDisconnect(UnifiApLogEvent item) =>
        item.Source.Equals("hostapd", StringComparison.OrdinalIgnoreCase) &&
        Regex.IsMatch(item.RawLine, @"\b(?:AP-STA-DISCONNECTED|disassociated|deauthenticated)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string LocalTime(DateTimeOffset value) =>
        value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz");
}
