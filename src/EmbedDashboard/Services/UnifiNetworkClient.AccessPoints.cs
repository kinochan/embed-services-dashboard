using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed partial class UnifiNetworkClient
{
    public async Task<UnifiAccessPointResult> GetAccessPointsAsync(
        string origin, string apiKey, string siteId, string certificateSha256,
        bool skipCertificateValidation, IReadOnlySet<string> addresses,
        CancellationToken cancellationToken = default)
    {
        var consoleUri = ValidateConsoleOrigin(origin);
        var pin = NormalizeFingerprint(certificateSha256);
        if (pin.Length > 0 && skipCertificateValidation)
        {
            throw new ArgumentException("Choose certificate pinning or skipping verification, not both.");
        }

        var baseUri = new Uri($"{consoleUri.GetLeftPart(UriPartial.Authority)}/proxy/network/integration/v1/");
        using var handler = CreateHandler(pin, skipCertificateValidation);
        using var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Add("X-API-Key", apiKey);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return await GetAccessPointsAsync(client, baseUri, siteId, addresses, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<UnifiAccessPointResult> GetAccessPointsAsync(
        HttpClient client, Uri baseUri, string siteId, IReadOnlySet<string> addresses,
        CancellationToken cancellationToken = default)
    {
        siteId = await ResolveSiteIdAsync(client, baseUri, siteId, cancellationToken).ConfigureAwait(false);

        var devices = await ReadPagesAsync(client, baseUri, $"sites/{siteId}/devices", cancellationToken)
            .ConfigureAwait(false);
        var warnings = new List<string>();
        List<JsonElement>? broadcasts = null;
        List<JsonElement>? networks = null;
        try
        {
            broadcasts = await ReadPagesAsync(client, baseUri, $"sites/{siteId}/wifi/broadcasts", cancellationToken)
                .ConfigureAwait(false);
            networks = await ReadPagesAsync(client, baseUri, $"sites/{siteId}/networks", cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (IsRequestFailure(exception, cancellationToken))
        {
            warnings.Add($"WiFi/Network configuration unavailable: {exception.Message}");
        }

        var result = new List<UnifiAccessPointInfo>();
        foreach (var device in devices)
        {
            if (!TryGetProperty(device, "features", out var features) ||
                features.ValueKind != JsonValueKind.Array ||
                !features.EnumerateArray().Any(feature => feature.ValueKind == JsonValueKind.String &&
                    feature.GetString() == "accessPoint"))
            {
                continue;
            }

            var ip = OptionalString(device, "ipAddress").Trim();
            if (!PingMonitorService.IsCanonicalIpv4(ip))
            {
                warnings.Add($"AP {GetRequiredString(device, "name")} has no usable IPv4 address and was not listed.");
                continue;
            }

            if (!addresses.Contains(ip))
            {
                continue;
            }

            var id = GetRequiredString(device, "id");
            if (!Guid.TryParse(id, out var deviceId))
            {
                throw new InvalidOperationException("UniFi returned an invalid device ID.");
            }

            var name = GetRequiredString(device, "name");
            var radio24 = "N/A";
            var radio5 = "N/A";
            var uptime = "N/A";
            var cpu = "N/A";
            var memory = "N/A";
            var traffic = "N/A";
            var retries = "N/A";
            JsonElement? deviceDetails = null;
            try
            {
                using var details = await GetJsonAsync(
                    client, new Uri(baseUri, $"sites/{siteId}/devices/{deviceId}"), cancellationToken)
                    .ConfigureAwait(false);
                deviceDetails = details.RootElement.Clone();
                (radio24, radio5) = FormatRadios(details.RootElement);
            }
            catch (Exception exception) when (IsRequestFailure(exception, cancellationToken))
            {
                warnings.Add($"{name} radio details: {exception.Message}");
            }

            JsonElement? latestStatistics = null;
            try
            {
                using var statistics = await GetJsonAsync(
                    client, new Uri(baseUri, $"sites/{siteId}/devices/{deviceId}/statistics/latest"), cancellationToken)
                    .ConfigureAwait(false);
                latestStatistics = statistics.RootElement.Clone();
                (uptime, cpu, memory, traffic, retries) = FormatStatistics(statistics.RootElement);
            }
            catch (Exception exception) when (IsRequestFailure(exception, cancellationToken))
            {
                warnings.Add($"{name} statistics: {exception.Message}");
            }

            var configuredNetworks = "N/A";
            if (broadcasts is not null)
            {
                try
                {
                    configuredNetworks = FormatNetworks(deviceId, broadcasts, networks);
                }
                catch (Exception exception) when (IsRequestFailure(exception, cancellationToken))
                {
                    warnings.Add($"{name} WiFi configuration: {exception.Message}");
                }
            }

            var rawApiJson = JsonSerializer.Serialize(new
            {
                siteId,
                device,
                deviceDetails,
                latestStatistics,
                wifiBroadcasts = broadcasts,
                networks
            });
            result.Add(new UnifiAccessPointInfo(ip, name, GetRequiredString(device, "model"),
                OptionalString(device, "firmwareVersion"), GetRequiredString(device, "state"),
                uptime, cpu, memory, traffic, radio24, radio5, retries,
                configuredNetworks, rawApiJson));
        }

        return new UnifiAccessPointResult(siteId, result, warnings);
    }

    private static async Task<List<JsonElement>> ReadPagesAsync(
        HttpClient client, Uri baseUri, string path, CancellationToken cancellationToken)
    {
        const int limit = 200;
        var items = new List<JsonElement>();
        var offset = 0;
        int? expectedTotal = null;
        while (true)
        {
            using var page = await GetJsonAsync(client, new Uri(baseUri, $"{path}?offset={offset}&limit={limit}"),
                cancellationToken).ConfigureAwait(false);
            var total = GetRequiredInt32(page.RootElement, "totalCount");
            var data = GetRequiredArray(page.RootElement, "data");
            if (total < 0 || (expectedTotal.HasValue && expectedTotal != total) ||
                data.GetArrayLength() > limit || data.GetArrayLength() > total - offset ||
                (data.GetArrayLength() == 0 && offset < total))
            {
                throw new InvalidOperationException("UniFi returned an inconsistent paginated response.");
            }

            expectedTotal = total;
            items.AddRange(data.EnumerateArray().Select(item => item.Clone()));
            offset += data.GetArrayLength();
            if (offset >= total)
            {
                return items;
            }
        }
    }

    internal static (string Radio24, string Radio5) FormatRadios(JsonElement device)
    {
        var bands = new Dictionary<double, List<string>>();
        if (TryGetProperty(device, "interfaces", out var interfaces) &&
            TryGetProperty(interfaces, "radios", out var radios) && radios.ValueKind == JsonValueKind.Array)
        {
            foreach (var radio in radios.EnumerateArray())
            {
                var frequency = GetRequiredDouble(radio, "frequencyGHz");
                var channel = OptionalNumber(radio, "channel", "0");
                var width = OptionalNumber(radio, "channelWidthMHz", "0");
                var power = OptionalString(radio, "txPowerMode");
                if (string.Equals(power, "CUSTOM", StringComparison.OrdinalIgnoreCase))
                {
                    power = "CUSTOM (dBm not exposed by documented API)";
                }

                var text = $"Ch {channel} · {width} MHz · power {power}";
                if (!bands.TryGetValue(frequency, out var values))
                {
                    bands[frequency] = values = [];
                }

                values.Add(text);
            }
        }

        return (bands.TryGetValue(2.4, out var two) ? string.Join("; ", two) : "N/A",
            bands.TryGetValue(5, out var five) ? string.Join("; ", five) : "N/A");
    }

    internal static (string Uptime, string Cpu, string Memory, string Traffic, string Retries) FormatStatistics(
        JsonElement stats)
    {
        var uptime = "N/A";
        if (TryGetProperty(stats, "uptimeSec", out var value) && value.ValueKind != JsonValueKind.Null)
        {
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var seconds) || !double.IsFinite(seconds) ||
                seconds < 0 || seconds >= TimeSpan.MaxValue.TotalSeconds)
            {
                throw new InvalidOperationException("UniFi returned an invalid AP uptime.");
            }

            var time = TimeSpan.FromSeconds(seconds);
            uptime = $"{(long)time.TotalDays}d {time.Hours}h {time.Minutes}m";
        }

        var cpu = FormatPercent(stats, "cpuUtilizationPct");
        var memory = FormatPercent(stats, "memoryUtilizationPct");
        var traffic = "N/A";
        if (TryGetProperty(stats, "uplink", out var uplink))
        {
            traffic = $"RX {FormatRate(uplink, "rxRateBps")} / TX {FormatRate(uplink, "txRateBps")}";
        }

        var retries = new List<string>();
        if (TryGetProperty(stats, "interfaces", out var interfaces) &&
            TryGetProperty(interfaces, "radios", out var radios) && radios.ValueKind == JsonValueKind.Array)
        {
            foreach (var radio in radios.EnumerateArray())
            {
                var frequency = GetRequiredDouble(radio, "frequencyGHz");
                retries.Add($"{frequency.ToString("0.##", CultureInfo.InvariantCulture)} GHz: {FormatPercent(radio, "txRetriesPct")}");
            }
        }

        return (uptime, cpu, memory, traffic, retries.Count > 0 ? string.Join(", ", retries) : "N/A");
    }

    internal static string FormatNetworks(Guid deviceId, IReadOnlyList<JsonElement> broadcasts, IReadOnlyList<JsonElement>? networks)
    {
        var vlans = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (networks is not null)
        {
            foreach (var network in networks)
            {
                vlans[GetRequiredString(network, "id")] = OptionalNumber(network, "vlanId", "0");
            }
        }

        var names = new List<string>();
        var unknownScope = false;
        foreach (var broadcast in broadcasts)
        {
            if (!TryGetProperty(broadcast, "enabled", out var enabled) || enabled.ValueKind != JsonValueKind.True)
            {
                continue;
            }

            if (TryGetProperty(broadcast, "broadcastingDeviceFilter", out var filter) &&
                filter.ValueKind != JsonValueKind.Null)
            {
                if (OptionalString(filter, "type") != "DEVICES" ||
                    !TryGetProperty(filter, "deviceIds", out var ids) || ids.ValueKind != JsonValueKind.Array)
                {
                    unknownScope = true;
                    continue;
                }

                if (!ids.EnumerateArray().Any(id => id.ValueKind == JsonValueKind.String &&
                    Guid.TryParse(id.GetString(), out var parsed) && parsed == deviceId))
                {
                    continue;
                }
            }

            var vlan = "N/A";
            if (TryGetProperty(broadcast, "network", out var networkRef) &&
                OptionalString(networkRef, "type") == "SPECIFIC" &&
                TryGetProperty(networkRef, "networkId", out var networkId) &&
                networkId.ValueKind == JsonValueKind.String &&
                vlans.TryGetValue(networkId.GetString() ?? "", out var vlanId))
            {
                vlan = vlanId;
            }

            var bands = "N/A";
            if (TryGetProperty(broadcast, "broadcastingFrequenciesGHz", out var frequencies) &&
                frequencies.ValueKind == JsonValueKind.Array)
            {
                bands = string.Join("/", frequencies.EnumerateArray()
                    .Where(frequency => frequency.ValueKind == JsonValueKind.Number)
                    .Select(frequency => frequency.GetDouble().ToString("0.##", CultureInfo.InvariantCulture)));
                if (bands.Length == 0) bands = "N/A";
            }

            var bandText = bands == "N/A" ? "bands N/A" : $"{bands} GHz";
            names.Add($"{GetRequiredString(broadcast, "name")} ({bandText}; VLAN {vlan})");
        }

        var text = names.Count > 0 ? string.Join(", ", names) : "N/A";
        return unknownScope ? $"{text} (tag/unknown scope not resolved)" : text;
    }

    private static string OptionalString(JsonElement element, string property) =>
        TryGetProperty(element, property, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : "N/A";

    private static string OptionalNumber(JsonElement element, string property, string format) =>
        TryGetProperty(element, property, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number.ToString(format, CultureInfo.InvariantCulture) : "N/A";

    private static string FormatPercent(JsonElement element, string property)
    {
        if (!TryGetProperty(element, property, out var value) || value.ValueKind == JsonValueKind.Null)
            return "N/A";
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) ||
            !double.IsFinite(number) || number is < 0 or > 100)
            throw new InvalidOperationException($"UniFi returned invalid {property}.");
        return number.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }

    private static string FormatRate(JsonElement element, string property)
    {
        if (!TryGetProperty(element, property, out var value) || value.ValueKind == JsonValueKind.Null)
            return "N/A";
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) ||
            !double.IsFinite(number) || number < 0)
            throw new InvalidOperationException($"UniFi returned invalid {property}.");
        return (number / 1_000_000).ToString("0.##", CultureInfo.InvariantCulture) + " Mbps";
    }

    private static bool IsRequestFailure(Exception exception, CancellationToken token) =>
        exception is HttpRequestException or JsonException or InvalidOperationException or FormatException ||
        exception is OperationCanceledException && !token.IsCancellationRequested;
}
