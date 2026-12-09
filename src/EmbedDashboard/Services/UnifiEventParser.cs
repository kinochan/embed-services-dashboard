using System.Text;
using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public sealed record UnifiLogEvent(
    DateTimeOffset ReceivedAt,
    string Name,
    string ClientMac,
    string AccessPoint,
    string Signal,
    string Reason,
    string Message,
    string RawCef = "",
    string ClientIp = "",
    string DeviceIp = "",
    string DeviceName = "",
    bool HasClientIdentity = false);

public static partial class UnifiEventParser
{
    private sealed record ParsedCef(
        string[] HeaderFields,
        Dictionary<string, string> ExtensionValues,
        IReadOnlyList<KeyValuePair<string, string>> ReadableFields,
        string RawCef);

    [GeneratedRegex(@"(?<!\\)(?:^| )([A-Za-z][A-Za-z0-9_]*)=", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionKey();

    public static bool TryParse(string text, DateTimeOffset receivedAt, out UnifiLogEvent? result)
    {
        result = null;
        if (!TryReadCef(text, out var cef) || cef is null)
            return false;

        var fields = cef.HeaderFields;
        var values = cef.ExtensionValues;
        string Get(string key) => values.GetValueOrDefault(key, "");
        var ap = Get("UNIFIconnectedToDeviceName");
        if (ap.Length == 0) ap = Get("UNIFIlastConnectedToDeviceName");
        if (ap.Length == 0) ap = Get("UNIFIdeviceName");
        var signal = Get("UNIFIWiFiRssi");
        if (signal.Length == 0) signal = Get("UNIFIlastConnectedToWiFiRssi");
        var name = Clean(fields[5]);
        var hasClientIdentity = name.Contains("Client", StringComparison.OrdinalIgnoreCase) ||
            values.Keys.Any(key => key.StartsWith("UNIFIclient", StringComparison.OrdinalIgnoreCase));
        result = new UnifiLogEvent(
            receivedAt, name, NormalizeMac(Get("UNIFIclientMac")), ap, signal, Get("reason"), Get("msg"),
            RawCef: cef.RawCef,
            ClientIp: Get("UNIFIclientIp"),
            DeviceIp: Get("UNIFIdeviceIp"),
            DeviceName: Get("UNIFIdeviceName"),
            HasClientIdentity: hasClientIdentity);
        return true;
    }

    public static IReadOnlyList<KeyValuePair<string, string>> GetReadableCefFields(string text) =>
        TryReadCef(text, out var cef) && cef is not null ? cef.ReadableFields : [];

    public static (string Name, DateTimeOffset ReceivedAt)? FindLastReportedNetwork(
        string readerMac, IEnumerable<string> readerMacs, IEnumerable<UnifiLogEvent> events)
    {
        var mac = NormalizeMac(readerMac);
        if (mac.Length == 0 || readerMacs.Count(value => NormalizeMac(value) == mac) != 1)
            return null;

        (string Name, DateTimeOffset ReceivedAt)? latest = null;
        foreach (var logEvent in events)
        {
            if (NormalizeMac(logEvent.ClientMac) != mac ||
                (latest is { } current && logEvent.ReceivedAt <= current.ReceivedAt))
                continue;

            var fields = GetReadableCefFields(logEvent.RawCef).Skip(7).ToArray();
            var name = new[] { "UNIFInetworkName", "networkName" }
                .SelectMany(alias => fields.Where(field =>
                    field.Key.Equals(alias, StringComparison.OrdinalIgnoreCase)))
                .Select(field => field.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            if (name is not null)
                latest = (name, logEvent.ReceivedAt);
        }

        return latest;
    }

    public static string NormalizeMac(string value)
    {
        var compact = value.Replace(":", "").Replace("-", "");
        if (compact.Length != 12 || !compact.All(Uri.IsHexDigit))
            return "";
        return string.Join(":", Enumerable.Range(0, 6).Select(i => compact.Substring(i * 2, 2))).ToUpperInvariant();
    }

    private static bool TryReadCef(string text, out ParsedCef? result)
    {
        result = null;
        var start = text.IndexOf("CEF:", StringComparison.Ordinal);
        if (start < 0 || text.Length > 8192)
            return false;

        var fields = new List<string>();
        var field = new StringBuilder();
        var index = start;
        for (; index < text.Length && fields.Count < 7; index++)
        {
            var ch = text[index];
            if (ch == '\\' && index + 1 < text.Length && text[index + 1] is '\\' or '|')
                field.Append(text[++index]);
            else if (ch == '|')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
                field.Append(ch);
        }

        if (fields.Count != 7 || fields[0] != "CEF:0" ||
            !fields[1].Equals("Ubiquiti", StringComparison.OrdinalIgnoreCase) ||
            !fields[2].Equals("UniFi Network", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(fields[5]))
            return false;

        var extension = text[index..];
        var matches = ExtensionKey().Matches(extension);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var readableFields = new List<KeyValuePair<string, string>>
        {
            new("CEF Version", fields[0]["CEF:".Length..]),
            new("Device Vendor", Clean(fields[1])),
            new("Device Product", Clean(fields[2])),
            new("Device Version", Clean(fields[3])),
            new("Signature ID", Clean(fields[4])),
            new("Name", Clean(fields[5])),
            new("Severity", Clean(fields[6]))
        };

        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var end = i + 1 < matches.Count ? matches[i + 1].Index : extension.Length;
            var key = match.Groups[1].Value;
            var value = Clean(extension[match.Index..end][match.Length..]);
            values[key] = value;
            readableFields.Add(new KeyValuePair<string, string>(key, value));
        }

        result = new ParsedCef(fields.ToArray(), values, readableFields, text[start..]);
        return true;
    }

    private static string Clean(string value)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch == '\\' && i + 1 < value.Length && value[i + 1] is '\\' or '=' or '|')
                ch = value[++i];
            if (!char.IsControl(ch))
                builder.Append(ch);
        }
        return builder.ToString().Trim();
    }
}
