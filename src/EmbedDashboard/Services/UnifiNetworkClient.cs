using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed partial class UnifiNetworkClient
{
    public async Task<UnifiCheckResult> CheckClientsAsync(
        string origin,
        string apiKey,
        string siteId,
        IReadOnlyList<string> readerIps,
        string certificateSha256,
        bool skipCertificateValidation,
        CancellationToken cancellationToken = default)
    {
        if (certificateSha256.Length > 0 && skipCertificateValidation)
        {
            throw new ArgumentException("Choose certificate pinning or skipping verification, not both.");
        }

        var consoleUri = ValidateConsoleOrigin(origin);
        var normalizedFingerprint = NormalizeFingerprint(certificateSha256);
        var baseUri = new Uri($"{consoleUri.GetLeftPart(UriPartial.Authority)}/proxy/network/integration/v1/");
        using var handler = CreateHandler(normalizedFingerprint, skipCertificateValidation);
        using var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Add("X-API-Key", apiKey);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");

        return await CheckClientsAsync(client, baseUri, siteId, readerIps, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<UnifiCheckResult> CheckClientsAsync(
        HttpClient client,
        Uri baseUri,
        string siteId,
        IReadOnlyList<string> readerIps,
        CancellationToken cancellationToken = default)
    {
        siteId = await ResolveSiteIdAsync(client, baseUri, siteId, cancellationToken).ConfigureAwait(false);
        var apCache = new Dictionary<Guid, AccessPointHealth>();
        var results = new List<UnifiClientMatch>(readerIps.Count);
        foreach (var ip in readerIps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filter = Uri.EscapeDataString($"ipAddress.eq('{ip}')");
            using var page = await GetJsonAsync(
                    client,
                    new Uri(baseUri, $"sites/{siteId}/clients?limit=2&filter={filter}"),
                    cancellationToken)
                .ConfigureAwait(false);
            var total = GetRequiredInt32(page.RootElement, "totalCount");
            var clients = GetRequiredArray(page.RootElement, "data");
            if (total < 0 ||
                (total == 0 && clients.GetArrayLength() != 0) ||
                (total == 1 && clients.GetArrayLength() != 1))
            {
                throw new InvalidOperationException("UniFi returned an inconsistent client page.");
            }

            if (total > 1)
            {
                results.Add(new UnifiClientMatch(ip, "Ambiguous IP", "", "", "", "", ""));
                continue;
            }

            if (total == 0)
            {
                results.Add(new UnifiClientMatch(ip, "Not found", "", "", "", "", ""));
                continue;
            }

            var clientRecord = clients[0];
            if (!string.Equals(GetRequiredString(clientRecord, "ipAddress"), ip, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("UniFi returned a client outside the requested IP filter.");
            }

            var type = GetRequiredString(clientRecord, "type");
            var accessPoint = "";
            var macAddress = "";
            var uptime = "";
            var retries = "";
            var healthError = "";
            var firmware = "";
            var channels = "";
            if (type is "WIRELESS" or "WIRED")
            {
                macAddress = GetRequiredString(clientRecord, "macAddress");
                if (type == "WIRELESS")
                {
                    if (!Guid.TryParse(GetRequiredString(clientRecord, "uplinkDeviceId"), out var deviceId))
                    {
                        throw new InvalidOperationException("UniFi returned an invalid access point ID.");
                    }

                    if (!apCache.TryGetValue(deviceId, out var health))
                    {
                        health = await ReadAccessPointHealthAsync(
                                client,
                                baseUri,
                                siteId,
                                deviceId,
                                cancellationToken)
                            .ConfigureAwait(false);
                        apCache.Add(deviceId, health);
                    }

                    accessPoint = health.Name;
                    uptime = health.Uptime;
                    retries = health.RadioRetries;
                    healthError = health.Error;
                    firmware = health.Firmware;
                    channels = health.Channels;
                }
            }

            results.Add(new UnifiClientMatch(
                ip,
                $"IP match: {type}",
                accessPoint,
                macAddress,
                uptime,
                retries,
                healthError,
                firmware,
                channels));
        }

        return new UnifiCheckResult(siteId, results);
    }

    public static Uri ValidateConsoleOrigin(string text)
    {
        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/")
        {
            throw new ArgumentException("Enter an HTTPS console origin only, e.g. https://192.168.1.1.");
        }

        if (string.Equals(uri.Host, "unifi.ui.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Use the local console address, not unifi.ui.com.");
        }

        return uri;
    }

    public static string NormalizeFingerprint(string fingerprint)
    {
        var value = fingerprint.Replace(":", "", StringComparison.Ordinal)
            .Replace(" ", "", StringComparison.Ordinal)
            .Trim();
        if ((value.Length > 0 && !value.All(Uri.IsHexDigit)) || value.Length is not (0 or 64))
        {
            throw new ArgumentException("Certificate SHA-256 must contain exactly 64 hexadecimal characters.");
        }

        return value.ToUpperInvariant();
    }

    private static HttpClientHandler CreateHandler(string fingerprint, bool skipCertificateValidation)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        if (fingerprint.Length > 0)
        {
            handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null &&
                string.Equals(
                    Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData())),
                    fingerprint,
                    StringComparison.OrdinalIgnoreCase);
        }
        else if (skipCertificateValidation)
        {
            handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null;
        }

        return handler;
    }

    private static async Task<JsonDocument> GetJsonAsync(
        HttpClient client,
        Uri uri,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(
                uri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken)
            .ConfigureAwait(false);
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            throw new HttpRequestException(
                $"UniFi returned HTTP {(int)response.StatusCode}. Redirects are not followed.");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"UniFi returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> ResolveSiteIdAsync(
        HttpClient client, Uri baseUri, string siteId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(siteId))
        {
            using var sites = await GetJsonAsync(client, new Uri(baseUri, "sites?limit=2"), cancellationToken)
                .ConfigureAwait(false);
            var total = GetRequiredInt32(sites.RootElement, "totalCount");
            var data = GetRequiredArray(sites.RootElement, "data");
            if (total != 1 || data.GetArrayLength() != 1)
            {
                throw new InvalidOperationException(
                    "UniFi did not return exactly one site. Enter the site UUID in Site ID.");
            }

            siteId = GetRequiredString(data[0], "id");
        }

        return Guid.TryParse(siteId, out var siteGuid)
            ? siteGuid.ToString()
            : throw new ArgumentException("Site ID must be a UUID.");
    }

    private static async Task<AccessPointHealth> ReadAccessPointHealthAsync(
        HttpClient client,
        Uri baseUri,
        string siteId,
        Guid deviceId,
        CancellationToken cancellationToken)
    {
        var deviceKey = deviceId.ToString();
        using var device = await GetJsonAsync(
                client,
                new Uri(baseUri, $"sites/{siteId}/devices/{deviceKey}"),
                cancellationToken)
            .ConfigureAwait(false);
        var name = GetRequiredString(device.RootElement, "name");
        var firmware = OptionalString(device.RootElement, "firmwareVersion");
        var channels = new List<string>();
        var error = "";
        try
        {
            var (radio24, radio5) = FormatRadios(device.RootElement);
            if (radio24 != "N/A") channels.Add($"2.4 GHz: {radio24}");
            if (radio5 != "N/A") channels.Add($"5 GHz: {radio5}");
        }
        catch (InvalidOperationException exception)
        {
            error = $"AP radio details: {exception.Message}";
        }
        var uptime = "N/A";
        var retries = "N/A";
        try
        {
            using var stats = await GetJsonAsync(
                    client,
                    new Uri(baseUri, $"sites/{siteId}/devices/{deviceKey}/statistics/latest"),
                    cancellationToken)
                .ConfigureAwait(false);
            if (TryGetProperty(stats.RootElement, "uptimeSec", out var uptimeElement) &&
                uptimeElement.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
            {
                if (uptimeElement.ValueKind != JsonValueKind.Number || !uptimeElement.TryGetDouble(out var seconds))
                {
                    throw new InvalidOperationException("UniFi returned an invalid AP uptime.");
                }

                if (double.IsNaN(seconds) ||
                    double.IsInfinity(seconds) ||
                    seconds < 0 ||
                    seconds > TimeSpan.MaxValue.TotalSeconds)
                {
                    throw new InvalidOperationException("UniFi returned an invalid AP uptime.");
                }

                var duration = TimeSpan.FromSeconds(seconds);
                uptime = $"{(long)duration.TotalDays}d {duration.Hours}h {duration.Minutes}m {duration.Seconds}s";
            }

            var radioValues = new List<string>();
            var interfaces = GetRequiredProperty(stats.RootElement, "interfaces");
            if (interfaces.ValueKind == JsonValueKind.Object &&
                TryGetProperty(interfaces, "radios", out var radios) &&
                radios.ValueKind == JsonValueKind.Array)
            {
                foreach (var radio in radios.EnumerateArray())
                {
                    var frequency = GetRequiredDouble(radio, "frequencyGHz");
                    var retryText = "N/A";
                    if (TryGetProperty(radio, "txRetriesPct", out var retryElement) &&
                        retryElement.ValueKind == JsonValueKind.Number)
                    {
                        var percent = retryElement.GetDouble();
                        if (double.IsNaN(percent) || double.IsInfinity(percent) || percent is < 0 or > 100)
                        {
                            throw new InvalidOperationException("UniFi returned an invalid AP radio retry percentage.");
                        }

                        retryText = percent.ToString("0.##", CultureInfo.InvariantCulture) + "%";
                    }

                    radioValues.Add(
                        $"{frequency.ToString("0.##", CultureInfo.InvariantCulture)} GHz: {retryText}");
                }
            }

            if (radioValues.Count > 0)
            {
                retries = string.Join(", ", radioValues);
            }
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            uptime = "Error";
            retries = "Error";
            error = string.IsNullOrEmpty(error)
                ? exception.Message
                : $"{error}; AP statistics: {exception.Message}";
        }

        return new AccessPointHealth(name, uptime, retries, error, firmware, string.Join("; ", channels));
    }

    private static JsonElement GetRequiredArray(JsonElement element, string propertyName)
    {
        var value = GetRequiredProperty(element, propertyName);
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException($"UniFi returned an unexpected response: {propertyName} is not an array.");
        }

        return value;
    }

    private static int GetRequiredInt32(JsonElement element, string propertyName)
    {
        var value = GetRequiredProperty(element, propertyName);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            throw new InvalidOperationException($"UniFi returned an unexpected response: invalid {propertyName}.");
        }

        return number;
    }

    private static double GetRequiredDouble(JsonElement element, string propertyName)
    {
        var value = GetRequiredProperty(element, propertyName);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number))
        {
            throw new InvalidOperationException($"UniFi returned an unexpected response: invalid {propertyName}.");
        }

        return number;
    }

    private static string GetRequiredString(JsonElement element, string propertyName)
    {
        var value = GetRequiredProperty(element, propertyName);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text)
        {
            throw new InvalidOperationException($"UniFi returned an unexpected response: invalid {propertyName}.");
        }

        return text;
    }

    private static JsonElement GetRequiredProperty(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out var value))
        {
            throw new InvalidOperationException($"UniFi returned an unexpected response: missing {propertyName}.");
        }

        return value;
    }

    private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            return element.TryGetProperty(propertyName, out value);
        }

        value = default;
        return false;
    }

    private sealed record AccessPointHealth(
        string Name, string Uptime, string RadioRetries, string Error, string Firmware, string Channels);
}
