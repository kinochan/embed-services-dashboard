using System.Net;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EmbedDashboard.Services;

const string site = "11111111-1111-1111-1111-111111111111";
const string ap = "22222222-2222-2222-2222-222222222222";
const string network = "33333333-3333-3333-3333-333333333333";
var baseUri = new Uri("https://example.test/proxy/network/integration/v1/");
var service = new UnifiNetworkClient();
var calls = new List<string>();
using var client = new HttpClient(new FakeHandler(request =>
{
    var path = request.RequestUri!.PathAndQuery;
    calls.Add(path);
    if (path.EndsWith("/devices?offset=0&limit=200"))
        return Ok("""{"totalCount":2,"data":[{"features":["accessPoint"],"id":"AP_ID","ipAddress":"10.0.0.2","name":"Lobby","model":"U6","state":"ONLINE","apSpecificField":"preserved"}]}""".Replace("AP_ID", ap));
    if (path.EndsWith("/devices?offset=1&limit=200"))
        return Ok("""{"totalCount":2,"data":[{"features":["switching"]}]}""");
    if (path.Contains("/wifi/broadcasts?"))
        return Ok("""{"totalCount":2,"data":[{"enabled":true,"name":"Guests","broadcastingFrequenciesGHz":[2.4,5],"network":{"type":"SPECIFIC","networkId":"NETWORK_ID"}},{"enabled":true,"name":"Scoped","broadcastingDeviceFilter":{"type":"DEVICE_TAGS"}}]}""".Replace("NETWORK_ID", network));
    if (path.Contains("/networks?"))
        return new HttpResponseMessage(HttpStatusCode.Forbidden);
    if (path.EndsWith("/statistics/latest"))
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    if (path.EndsWith($"/devices/{ap}"))
        return Ok("""{"interfaces":{"radios":[{"frequencyGHz":2.4,"channel":6,"channelWidthMHz":20,"txPowerMode":"AUTO"},{"frequencyGHz":5,"channel":36,"channelWidthMHz":80,"txPowerMode":"CUSTOM"}]},"hardwareRevision":"3"}""");
    throw new Exception($"Unexpected request {path}");
}));

var result = await service.GetAccessPointsAsync(client, baseUri, site,
    PingMonitorService.GetIpv4Range("10.0.0.1", "10.0.0.3").ToHashSet());
Require(result.Devices.Count == 1, "Only access points should be returned.");
var device = result.Devices[0];
Require(device.Radio24.Contains("Ch 6") && device.Radio5.Contains("Ch 36"), "Radio bands were not parsed.");
Require(device.Radio5.Contains("CUSTOM (dBm not exposed by documented API)"),
    "Custom radio power must explain that the documented API omits its dBm value.");
Require(device.Networks.Contains("Guests (2.4/5 GHz; VLAN N/A)") &&
        device.Networks.Contains("tag/unknown scope not resolved") &&
        !device.Networks.Contains("Scoped"), "Partial VLAN and scoped SSID handling failed.");
Require(device.Uptime == "N/A" && result.Warnings.Count == 2, "Optional failures must be reported.");
using (var rawData = JsonDocument.Parse(device.RawApiJson))
{
    Require(rawData.RootElement.GetProperty("device").GetProperty("apSpecificField").GetString() == "preserved" &&
            rawData.RootElement.GetProperty("deviceDetails").GetProperty("hardwareRevision").GetString() == "3" &&
            rawData.RootElement.GetProperty("latestStatistics").ValueKind == JsonValueKind.Null &&
            rawData.RootElement.GetProperty("wifiBroadcasts")[0].GetProperty("name").GetString() == "Guests",
        "Full UniFi endpoint data was not retained for AP details.");
}
Require(calls.Any(path => path.Contains("offset=1")), "Pagination did not fetch the next page.");

var rangeCalls = new List<string>();
using var rangeClient = new HttpClient(new FakeHandler(request =>
{
    var path = request.RequestUri!.PathAndQuery;
    rangeCalls.Add(path);
    if (path.Contains("/devices?"))
        return Ok("""
        {"totalCount":5,"data":[
          {"features":["accessPoint"],"id":"44444444-4444-4444-4444-444444444441","ipAddress":"10.0.0.253","name":"Before","model":"U6","state":"ONLINE"},
          {"features":["accessPoint"],"id":"44444444-4444-4444-4444-444444444442","ipAddress":"10.0.0.254","name":"Start","model":"U6","state":"ONLINE"},
          {"features":["accessPoint"],"id":"44444444-4444-4444-4444-444444444443","ipAddress":"10.0.1.0","name":"Middle","model":"U6","state":"ONLINE"},
          {"features":["accessPoint"],"id":"44444444-4444-4444-4444-444444444444","ipAddress":"10.0.1.1","name":"End","model":"U6","state":"ONLINE"},
          {"features":["accessPoint"],"id":"44444444-4444-4444-4444-444444444445","ipAddress":"10.0.1.2","name":"After","model":"U6","state":"ONLINE"}
        ]}
        """);
    if (path.Contains("/wifi/broadcasts?") || path.Contains("/networks?"))
        return Ok("""{"totalCount":0,"data":[]}""");
    if (path.Contains("/devices/"))
        return Ok("{}");
    throw new Exception($"Unexpected request {path}");
}));
var rangeResult = await service.GetAccessPointsAsync(rangeClient, baseUri, site,
    PingMonitorService.GetIpv4Range("10.0.0.254", "10.0.1.1").ToHashSet());
Require(rangeResult.Devices.Select(item => item.Ip).SequenceEqual(
        new[] { "10.0.0.254", "10.0.1.0", "10.0.1.1" }),
    "UniFi must include both range endpoints and exclude addresses outside the saved range.");
Require(!rangeCalls.Any(path => path.Contains("444444444441") || path.Contains("444444444445")) &&
        rangeCalls.Count(path => path.Contains("/devices/")) == 6,
    "UniFi must not request details or statistics for out-of-range APs.");

using var broadcast = JsonDocument.Parse("""
[
  {"enabled":true,"name":"Specific","broadcastingDeviceFilter":{"type":"DEVICES","deviceIds":["AP_ID"]},"network":{"type":"SPECIFIC","networkId":"NETWORK_ID"}},
  {"enabled":true,"name":"Other","broadcastingDeviceFilter":{"type":"DEVICES","deviceIds":["SITE_ID"]}},
  {"enabled":true,"name":"Native","network":{"type":"NATIVE"}},
  {"enabled":false,"name":"Disabled"}
]
""".Replace("AP_ID", ap).Replace("SITE_ID", site).Replace("NETWORK_ID", network));
using var networkData = JsonDocument.Parse("""[{"id":"NETWORK_ID","vlanId":42}]""".Replace("NETWORK_ID", network));
var names = UnifiNetworkClient.FormatNetworks(Guid.Parse(ap),
    broadcast.RootElement.EnumerateArray().ToArray(), networkData.RootElement.EnumerateArray().ToArray());
Require(names.Contains("Specific (bands N/A; VLAN 42)") && names.Contains("Native (bands N/A; VLAN N/A)") &&
        !names.Contains("Other") && !names.Contains("Disabled"), "SSID scope or VLAN mapping failed.");

using var stats = JsonDocument.Parse("""{"uptimeSec":90061,"cpuUtilizationPct":20.5,"memoryUtilizationPct":30,"uplink":{"rxRateBps":2000000,"txRateBps":3000000},"interfaces":{"radios":[{"frequencyGHz":5,"txRetriesPct":2.5}]}}""");
var health = UnifiNetworkClient.FormatStatistics(stats.RootElement);
Require(health.Uptime == "1d 1h 1m" && health.Cpu == "20.5%" &&
        health.Traffic == "RX 2 Mbps / TX 3 Mbps" && health.Retries.Contains("2.5%"),
    "Statistics formatting failed.");

var readerCalls = new List<string>();
using var readerClient = new HttpClient(new FakeHandler(request =>
{
    var path = Uri.UnescapeDataString(request.RequestUri!.PathAndQuery);
    readerCalls.Add(path);
    if (path.Contains("/clients?"))
    {
        var ip = path.Contains("10.0.0.10") ? "10.0.0.10" :
            path.Contains("10.0.0.11") ? "10.0.0.11" : "10.0.0.12";
        if (ip == "10.0.0.12")
            return Ok("""{"totalCount":1,"data":[{"ipAddress":"10.0.0.12","type":"WIRED","macAddress":"00:00:00:00:00:12"}]}""");
        return Ok("""{"totalCount":1,"data":[{"ipAddress":"IP","type":"WIRELESS","macAddress":"00:00:00:00:00:10","uplinkDeviceId":"AP_ID"}]}"""
            .Replace("IP", ip).Replace("AP_ID", ap));
    }
    if (path.EndsWith("/statistics/latest"))
        return Ok("""{"uptimeSec":60,"interfaces":{"radios":[{"frequencyGHz":2.4,"txRetriesPct":15.7}]}}""");
    if (path.EndsWith($"/devices/{ap}"))
        return Ok("""{"name":"Lobby","firmwareVersion":"7.1.2","interfaces":{"radios":[{"frequencyGHz":2.4,"channel":6,"channelWidthMHz":20,"txPowerMode":"AUTO"},{"frequencyGHz":5,"channel":36,"channelWidthMHz":80,"txPowerMode":"AUTO"}]}}""");
    throw new Exception($"Unexpected request {path}");
}));
var readerResults = await service.CheckClientsAsync(readerClient, baseUri, site,
    ["10.0.0.10", "10.0.0.11", "10.0.0.12"]);
foreach (var match in readerResults.Results.Take(2))
{
    Require(match.AccessPointFirmware == "7.1.2" &&
            match.AccessPointChannels.Contains("2.4 GHz: Ch 6") &&
            match.AccessPointChannels.Contains("5 GHz: Ch 36") &&
            match.RadioRetries.Contains("15.7%") && match.AccessPointUptime == "0d 0h 1m 0s",
        "Wireless reader must receive the matched AP firmware, radios and health.");
}
Require(readerResults.Results[2].AccessPointFirmware == "" &&
        readerResults.Results[2].AccessPointChannels == "" &&
        readerCalls.Count(path => path.EndsWith($"/devices/{ap}")) == 1 &&
        readerCalls.Count(path => path.EndsWith("/statistics/latest")) == 1,
    "Wired readers must not inherit AP details, and shared APs must be fetched only once.");

using var partialReaderClient = new HttpClient(new FakeHandler(request =>
{
    var path = request.RequestUri!.AbsolutePath;
    if (path.EndsWith("/clients"))
        return Ok("""{"totalCount":1,"data":[{"ipAddress":"10.0.0.10","type":"WIRELESS","macAddress":"00:00:00:00:00:10","uplinkDeviceId":"AP_ID"}]}""".Replace("AP_ID", ap));
    if (path.EndsWith("/statistics/latest"))
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    if (path.EndsWith($"/devices/{ap}"))
        return Ok("""{"name":"Lobby","interfaces":{"radios":[{"channel":6}]}}""");
    throw new Exception($"Unexpected request {path}");
}));
var partialReader = (await service.CheckClientsAsync(partialReaderClient, baseUri, site, ["10.0.0.10"])).Results[0];
Require(partialReader.AccessPointFirmware == "N/A" && partialReader.AccessPointChannels == "" &&
        partialReader.AccessPointUptime == "Error" &&
        partialReader.HealthError.Contains("AP radio details") && partialReader.HealthError.Contains("503"),
    "Missing firmware, invalid radios and statistics failures must be reported without losing the AP match.");

using var invalidClient = new HttpClient(new FakeHandler(_ =>
    Ok("""{"totalCount":1,"data":[]}""")));
try
{
    await service.GetAccessPointsAsync(invalidClient, baseUri, site,
        PingMonitorService.GetIpv4Range("10.0.0.1", "10.0.0.3").ToHashSet());
    throw new Exception("Inconsistent pagination was accepted.");
}
catch (InvalidOperationException exception) when (exception.Message.Contains("inconsistent paginated"))
{
}

var received = DateTimeOffset.UtcNow;
const string cef = """
<134>Dec  4 14:00:00 console CEF:0|Ubiquiti|UniFi Network|9.3.33|401|WiFi Client Disconnected|2|UNIFIclientMac=0a:be:db:c8:0d:81 UNIFIclientIP=198.18.6.1 UNIFIdeviceIp=198.18.6.3 UNIFIdeviceName=Lobby AP UNIFIlastConnectedToDeviceName=Lobby AP UNIFIlastConnectedToWiFiRssi=-77 UNIFIcustomFutureField=preserved reason=Client\=left msg=Reader left the AP
""";
Require(UnifiEventParser.TryParse(cef, received, out var disconnect) && disconnect is not null &&
        disconnect.ClientMac == "0A:BE:DB:C8:0D:81" && disconnect.AccessPoint == "Lobby AP" &&
        disconnect.Signal == "-77" && disconnect.Reason == "Client=left" &&
        disconnect.Message == "Reader left the AP" && disconnect.HasClientIdentity &&
        disconnect.ClientIp == "198.18.6.1" && disconnect.DeviceIp == "198.18.6.3" &&
        disconnect.DeviceName == "Lobby AP" &&
        disconnect.RawCef == cef[cef.IndexOf("CEF:", StringComparison.Ordinal)..],
    "UniFi CEF disconnect fields were not parsed correctly.");
var parsedDisconnect = disconnect ?? throw new Exception("UniFi CEF event unexpectedly parsed as null.");
var readableCefFields = UnifiEventParser.GetReadableCefFields(parsedDisconnect.RawCef);
Require(readableCefFields.Count == 16 &&
        readableCefFields[0].Key == "CEF Version" && readableCefFields[0].Value == "0" &&
        readableCefFields[1].Key == "Device Vendor" && readableCefFields[1].Value == "Ubiquiti" &&
        readableCefFields.Any(field => field.Key == "UNIFIcustomFutureField" && field.Value == "preserved") &&
        readableCefFields.Any(field => field.Key == "reason" && field.Value == "Client=left") &&
        readableCefFields.Any(field => field.Key == "msg" && field.Value == "Reader left the AP"),
    "Readable CEF fields must include the complete header and every extension field.");
Require(!UnifiEventParser.TryParse(cef.Replace("Ubiquiti", "Other"), received, out _) &&
        !UnifiEventParser.TryParse("CEF:0|Ubiquiti|UniFi Network|broken", received, out _) &&
        !UnifiEventParser.TryParse(new string('x', 8193) + cef, received, out _),
    "Non-UniFi, malformed, and oversized messages must be rejected.");
Require(UnifiEventParser.NormalizeMac("0a-be-db-c8-0d-81") == "0A:BE:DB:C8:0D:81" &&
        UnifiEventParser.NormalizeMac("not-a-mac") == "", "MAC normalization failed.");

var readerMac = "0a-be-db-c8-0d-81";
var earlierNetwork = parsedDisconnect with
{
    ReceivedAt = received.AddMinutes(-10),
    RawCef = parsedDisconnect.RawCef + " UNIFInetworkName=Old Network"
};
var latestNetwork = parsedDisconnect with
{
    ReceivedAt = received.AddMinutes(-2),
    RawCef = parsedDisconnect.RawCef + @" networkName=Game\=Floor"
};
var noNetwork = parsedDisconnect with { ReceivedAt = received };
var otherReader = parsedDisconnect with
{
    ReceivedAt = received.AddMinutes(-1),
    ClientMac = "00:00:00:00:00:01",
    RawCef = parsedDisconnect.RawCef + " UNIFInetworkName=Other"
};
UnifiLogEvent[] networkEvents = [latestNetwork, otherReader, earlierNetwork, noNetwork];
var lastNetwork = UnifiEventParser.FindLastReportedNetwork(readerMac, [readerMac], networkEvents);
Require(lastNetwork is { Name: "Game=Floor" } && lastNetwork.Value.ReceivedAt == latestNetwork.ReceivedAt,
    "Reader network must come from the newest matching event containing a network name.");
Require(UnifiEventParser.FindLastReportedNetwork(readerMac, [readerMac], [earlierNetwork])
        is { Name: "Old Network" },
    "The UniFi network-name field must be recognized.");
Require(UnifiEventParser.FindLastReportedNetwork(readerMac, [readerMac, "0A:BE:DB:C8:0D:81"], networkEvents) is null &&
        UnifiEventParser.FindLastReportedNetwork("", [""], networkEvents) is null &&
        UnifiEventParser.FindLastReportedNetwork(readerMac, [readerMac], [noNetwork, otherReader]) is null,
    "Missing, ambiguous or nonmatching reader identities and events must not report a network.");

Require(UnifiSyslogFirewall.TryParseEndpoint("192.168.1.1", "514", out var sender, out var port) &&
        sender.Equals(IPAddress.Parse("192.168.1.1")) && port == 5514 &&
        !UnifiSyslogFirewall.TryParseEndpoint("192.168.1.1; Remove-Item x", "514", out _, out _) &&
        !UnifiSyslogFirewall.TryParseEndpoint("224.0.0.1", "514", out _, out _) &&
        !UnifiSyslogFirewall.TryParseEndpoint("192.168.1.1", "0", out _, out _),
    "Firewall sender or port validation failed.");

if (OperatingSystem.IsWindows())
{
    var script = UnifiSyslogFirewall.CreateScript(sender, port);
    const string createMock = """
        function Get-NetFirewallRule {
            [CmdletBinding()] param([string]$PolicyStore)
            Write-Progress -Activity 'Loading firewall module'
            if ($PolicyStore -ne 'PersistentStore') { throw 'Incorrect policy store' }
        }
        function New-NetFirewallRule {
            [CmdletBinding()] param([string]$Name, [string]$DisplayName, [string]$Direction,
                [string]$Action, [string]$Enabled, [string]$Profile, [string]$Protocol,
                [string]$LocalPort, [string]$RemoteAddress)
            if ($Name -ne 'EmbedDashboard-UniFiSyslog-5514-192.168.1.1' -or
                $Direction -ne 'Inbound' -or $Action -ne 'Allow' -or $Enabled -ne 'True' -or
                $Profile -ne 'Any' -or $Protocol -ne 'UDP' -or $LocalPort -ne '5514' -or
                $RemoteAddress -ne '192.168.1.1') { throw 'Incorrect firewall scope' }
            $script:created = $true
        }
        """;
    var created = await RunMockFirewallScriptAsync(createMock, script + "\nif (-not $script:created) { throw 'Rule was not created' }");
    Require(created.ExitCode == 0 && created.Output.Contains("Firewall rule created") &&
            string.IsNullOrWhiteSpace(created.Error),
        $"Mock firewall rule creation failed: {created.Error}");

    const string existingMock = """
        function Get-NetFirewallRule {
            [CmdletBinding()] param([string]$PolicyStore)
            [pscustomobject]@{ Name = 'EmbedDashboard-UniFiSyslog-5514-192.168.1.1' }
        }
        function New-NetFirewallRule { throw 'Existing rule must not be changed' }
        """;
    var existing = await RunMockFirewallScriptAsync(existingMock, script);
    Require(existing.ExitCode == 0 && existing.Output.Contains("already exists"),
        $"Existing firewall rules were not preserved: {existing.Error}");

    const string failingMock = """
        function Get-NetFirewallRule { [CmdletBinding()] param([string]$PolicyStore) }
        function New-NetFirewallRule {
            [CmdletBinding()] param([string]$Name, [string]$DisplayName, [string]$Direction,
                [string]$Action, [string]$Enabled, [string]$Profile, [string]$Protocol,
                [string]$LocalPort, [string]$RemoteAddress)
            throw 'Access denied in test'
        }
        """;
    var failed = await RunMockFirewallScriptAsync(failingMock, script);
    Require(failed.ExitCode != 0 && failed.Error.Contains("Access denied in test"),
        "Firewall failures must be reported, not treated as success.");
}

Console.WriteLine("UniFi AP tests passed.");

static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };
static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static async Task<(int ExitCode, string Output, string Error)> RunMockFirewallScriptAsync(string mock, string script)
{
    var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    start.ArgumentList.Add("-NoProfile");
    start.ArgumentList.Add("-NonInteractive");
    start.ArgumentList.Add("-EncodedCommand");
    start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(mock + "\n" + script)));
    using var process = Process.Start(start) ?? throw new Exception("Could not start PowerShell test.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await output, await error);
}

sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
