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
    [GeneratedRegex(@"(?<!\\)(?:^| )([A-Za-z][A-Za-z0-9_]*)=", RegexOptions.CultureInvariant)]
    private static partial Regex ExtensionKey();

    public static bool TryParse(string text, DateTimeOffset receivedAt, out UnifiLogEvent? result)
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
        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var end = i + 1 < matches.Count ? matches[i + 1].Index : extension.Length;
            values[match.Groups[1].Value] = Clean(extension[match.Index..end][match.Length..]);
        }

        string Get(string key) => values.GetValueOrDefault(key, "");
        var ap = Get("UNIFIconnectedToDeviceName");
        if (ap.Length == 0) ap = Get("UNIFIlastConnectedToDeviceName");
        if (ap.Length == 0) ap = Get("UNIFIdeviceName");
        var signal = Get("UNIFIWiFiRssi");
        if (signal.Length == 0) signal = Get("UNIFIlastConnectedToWiFiRssi");
        var name = Clean(fields[5]);
        var hasClientIdentity = name.Contains("Client", StringComparison.OrdinalIgnoreCase) ||
            values.Keys.Any(key => key.StartsWith("UNIFIclient", StringComparison.OrdinalIgnoreCase));
        result = new UnifiLogEvent(receivedAt, name, NormalizeMac(Get("UNIFIclientMac")),
            ap, signal, Get("reason"), Get("msg"), text[start..],
            Get("UNIFIclientIp"), Get("UNIFIdeviceIp"), Get("UNIFIdeviceName"), hasClientIdentity);
        return true;
    }

    public static string NormalizeMac(string value)
    {
        var compact = value.Replace(":", "").Replace("-", "");
        if (compact.Length != 12 || !compact.All(Uri.IsHexDigit))
            return "";
        return string.Join(":", Enumerable.Range(0, 6).Select(i => compact.Substring(i * 2, 2))).ToUpperInvariant();
    }

    private static string Clean(string value)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < value.Length && builder.Length < 1024; i++)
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
