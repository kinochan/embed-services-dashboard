using System.Net;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EmbedDashboard.Services;

TestDeepDiagnostics();
if (args.Contains("--diagnostics-only"))
{
    Console.WriteLine("UniFi deep diagnostics tests passed.");
    return;
}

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

static void TestDeepDiagnostics()
{
    var zone = TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");
    var received = new DateTimeOffset(2026, 12, 23, 12, 10, 30, TimeSpan.FromHours(-8));
    const string cef = "CEF:0|Ubiquiti|UniFi Network|9.3|401|WiFi Client Disconnected|2|UNIFIclientMac=AA:BB:CC:DD:EE:FF reason=8";
    Require(UnifiEventParser.TryParse("<134>Dec 23 12:10:22 console " + cef, received, out var parsed, zone) &&
            parsed?.EventAt == received.AddSeconds(-8) && parsed.TimeSource.Contains("year inferred") &&
            parsed.SyslogPrefix == "<134>Dec 23 12:10:22 console ",
        "Yearless syslog event time must use the configured timezone and inferred year.");
    Require(UnifiEventParser.TryParse(cef + " rt=2026-12-23T12:10:24-08:00", received, out var rt, zone) &&
            rt?.EventAt == received.AddSeconds(-6) && rt.TimeSource == "CEF rt",
        "A zoned CEF rt must be used as event time.");
    var sampleReceived = new DateTimeOffset(2026, 12, 23, 13, 24, 30, TimeSpan.FromHours(-8));
    const string sampleUtc = "2026-12-23T21:23:22.123Z";
    var sampleCef = cef + $" UNIFIutcTime={sampleUtc} rt=2026-12-23T21:24:00Z";
    Require(UnifiEventParser.TryParse(sampleCef, sampleReceived, out var sample, zone) &&
            sample?.EventAt == DateTimeOffset.Parse(sampleUtc) && sample.TimeSource == "UNIFIutcTime" &&
            sample.EffectiveLocalAt.Offset == sample.EventAt.Value.ToLocalTime().Offset,
        "UniFi's explicit event time must take precedence over CEF receipt time.");
    Require(UnifiEventParser.TryParse(cef + " UNIFIutcTime=invalid rt=2026-12-23T21:24:00Z",
                sampleReceived, out var invalidUtc, zone) && invalidUtc?.TimeSource == "CEF rt",
        "An invalid UniFi timestamp must fall back to a valid CEF timestamp.");
    Require(UnifiEventParser.TryParse(cef + " UNIFIutcTime=2026-12-23T21:23:22.123",
                sampleReceived, out var noUtcOffset, zone) && noUtcOffset is { EventAt: null },
        "An unzoned UniFi timestamp must not be interpreted as UTC.");
    const string detailedCef =
        "CEF:0|Ubiquiti|UniFi Network|11.1.65|401|WiFi Client Disconnected|2|" +
        "UNIFIcategory=Client Devices UNIFIhost=Example Console " +
        "UNIFIlastConnectedToDeviceName=Games AP UNIFIlastConnectedToDeviceIp=10.0.0.2 " +
        "UNIFIlastConnectedToDeviceMac=00:11:22:33:44:55 UNIFIlastConnectedToDeviceModel=U6-Pro " +
        "UNIFIlastConnectedToDeviceVersion=8.8.16 UNIFIclientAlias=Example Reader " +
        "UNIFIclientHostname=STS001 UNIFIclientIp=10.0.0.23 UNIFIclientMac=AA:BB:CC:DD:EE:FF " +
        "UNIFIwifiChannel=6 UNIFIwifiChannelWidth=20 UNIFIwifiName=ExampleWiFi UNIFIwifiBand=ng " +
        "UNIFIwifiAirtimeUtilization=23 UNIFIwifiInterference=13 UNIFIlastConnectedToWiFiRssi=-65 " +
        "UNIFIduration=12m 34s UNIFIusageDown=12.34 KB UNIFIusageUp=56.78 KB " +
        "UNIFInetworkName=Example VLAN UNIFInetworkSubnet=10.0.0.0/24 UNIFInetworkVlan=20 " +
        "UNIFIutcTime=2026-12-23T21:23:22.123Z UNIFIfutureField=preserved msg=Reader disconnected";
    Require(UnifiEventParser.TryParse(detailedCef, sampleReceived, out var detailed) && detailed is not null,
        "The representative CEF event must parse.");
    var formatted = UnifiEventDetailsFormatter.Format(detailed!);
    string[] expected =
    [
        "Event:", "Client:", "Alias: Example Reader", "Hostname: STS001", "MAC: AA:BB:CC:DD:EE:FF",
        "Access point:", "Name: Games AP", "IP: 10.0.0.2", "Model: U6-Pro", "Firmware: 8.8.16",
        "Wi-Fi:", "Channel: 6", "Channel width: 20", "Signal: -65", "Airtime utilization: 23",
        "Interference: 13", "Network:", "VLAN ID: 20", "Time connected: 12m 34s",
        "Data downloaded: 12.34 KB", "Data uploaded: 56.78 KB",
        "Reported UTC time: 2026-12-23T21:23:22.123Z", "UNIFIfutureField: preserved",
        "Details: Reader disconnected"
    ];
    Require(expected.All(formatted.Contains) &&
            formatted.Contains($"Event time (local): {detailed!.EffectiveAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}") &&
            !formatted.Contains("UNIFIwifiChannel:") &&
            !formatted.Contains("Reason:") && formatted.IndexOf("Client:", StringComparison.Ordinal) <
            formatted.IndexOf("Access point:", StringComparison.Ordinal),
        "Known fields must appear in readable groups, unknown fields must be retained, and missing reasons must not be invented.");
    var compactDetails = UnifiEventDetailsFormatter.Format(detailed!, [detailed!], [], showDetailedFields: false);
    Require(compactDetails.Contains("Alias: Example Reader") && compactDetails.Contains("MAC: AA:BB:CC:DD:EE:FF") &&
            compactDetails.Contains("Name: Games AP") && compactDetails.Contains("Signal: -65") &&
            compactDetails.Contains("Details: Reader disconnected") && compactDetails.Contains("Diagnostic summary:") &&
            !compactDetails.Contains("CEF header:") && !compactDetails.Contains("UNIFIfutureField:") &&
            !compactDetails.Contains("Channel width:"),
        "Compact details must retain key evidence and the diagnostic summary without the extra fields.");
    Require(UnifiEventParser.TryParse(cef + " rt=2026-12-23T12:10:24", received, out var noZone, zone) &&
            noZone is { EventAt: null } && noZone.TimeSource.Contains("fallback"),
        "A timezone-free CEF rt without a usable syslog timestamp must fall back to receipt.");
    Require(UnifiEventParser.TryParse(cef + " rt=12:10:24-08:00", received, out var noDate, zone) &&
            noDate is { EventAt: null }, "A CEF time without an explicit date must not invent one.");
    Require(UnifiEventParser.TryParse(cef + " rt=1798056624", received, out var seconds, zone) &&
            seconds is { EventAt: null }, "Epoch seconds must not be interpreted as milliseconds in 1970.");
    var epoch = received.AddSeconds(-6).ToUnixTimeMilliseconds();
    Require(UnifiEventParser.TryParse(cef + $" rt={epoch}", received, out var epochEvent, zone) &&
            epochEvent?.EventAt == received.AddSeconds(-6), "CEF epoch milliseconds must be parsed.");
    var fallbackTime = new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.FromHours(-8));
    Require(UnifiEventParser.TryParse("<134>Nov  1 01:30:00 console " + cef, fallbackTime, out var ambiguous, zone) &&
            ambiguous?.EventAt is null, "Ambiguous daylight-saving timestamps must not be guessed.");
    Require(UnifiEventParser.TryParse("<134>Dec 23 12:20:00 console " + cef, received, out var future, zone) &&
            future?.EventAt is null, "Future clock skew must not be mistaken for the previous year.");
    var newYear = new DateTimeOffset(2027, 1, 1, 0, 0, 3, TimeSpan.FromHours(-8));
    Require(UnifiEventParser.TryParse("<134>Dec 31 23:59:59 console " + cef, newYear, out var rollover, zone) &&
            rollover?.EventAt == newYear.AddSeconds(-4), "Year rollover was not inferred correctly.");

    const string logLine = "Wed Dec 23 12:10:22 2026 daemon.info hostapd: wlan0: STA aa:bb:cc:dd:ee:ff IEEE 802.11: disassociated reason=8";
    Require(UnifiApLogParser.TryParse(logLine, "10.0.0.2", "AP2", received, zone, out var apEvent) &&
            apEvent?.EventAt == received.AddSeconds(-8) && apEvent.ClientMac == "AA:BB:CC:DD:EE:FF",
        "AP log time, source and client identity must be parsed.");
    Require(UnifiApLogParser.TryParse("Dec 23 12:10:24 hostapd: aa:bb:cc:dd:ee:ff WPA: handshake completed",
                "10.0.0.2", "AP2", received, zone, out var handshake) && handshake is not null,
        "Yearless AP WPA evidence must parse.");
    Require(UnifiApLogParser.TryParse("Dec 23 12:10:24 hostapd: aa:bb:cc:dd:ee:ff 11:22:33:44:55:66",
                "10.0.0.2", "AP2", received, zone, out var multiple) && multiple?.ClientMac == "ambiguous",
        "A line with multiple MACs must not be attributed to an arbitrary client.");
    Require(!UnifiApLogParser.TryParse("Nov  1 01:30:00 hostapd: aa:bb:cc:dd:ee:ff",
                "10.0.0.2", "AP2", fallbackTime, zone, out _),
        "Ambiguous AP timestamps must not be correlated.");

    var selected = parsed ?? throw new Exception("Missing disconnect.");
    Require(selected.DisplayReason.Contains("8 - the sending station is leaving") &&
            selected.DisplayReason.Contains("if IEEE 802.11 reason code") &&
            UnifiEventDetailsFormatter.Format(selected).Contains($"Reason: {selected.DisplayReason}") &&
            selected.Reason == "8" && !JsonSerializer.Serialize(selected).Contains("DisplayReason"),
        "A known CEF disconnect reason should be described for display without changing stored evidence.");
    Require((selected with { Reason = "999" }).DisplayReason == "999" &&
            (selected with { Reason = "8.5" }).DisplayReason == "8.5" &&
            (selected with { Reason = "" }).DisplayReason == "" &&
            (selected with { Name = "WiFi Client Connected" }).DisplayReason == "8",
        "Unknown, absent, non-code and non-disconnect reasons must not be interpreted.");
    var connect = selected with { Name = "WiFi Client Connected", EventAt = selected.EffectiveAt.AddSeconds(6) };
    var otherAp = apEvent! with { AccessPointIp = "10.0.0.3", RawLine = "other AP must not appear" };
    var text = UnifiDiagnosticTimeline.Format(selected, [selected, connect], [apEvent!, handshake!, otherAp], "10.0.0.2");
    Require(text.Contains("connection appeared 6 seconds later") && text.Contains("reason=8") &&
            text.Contains("WPA handshake completed") && text.Contains("code 8") &&
            text.Contains("sending station is leaving") && text.Contains("Nearby client AP reason:") &&
            text.Contains("relation to the selected event is not confirmed") &&
            !text.Contains("other AP must not appear") && text.Contains("not a confirmed root cause"),
        "Timeline must correlate the correct AP and report evidence and the observed interval.");
    Require(!UnifiDiagnosticTimeline.Format(selected, [selected, connect], [apEvent!], "").Contains("reason=8"),
        "Ambiguous AP identity must not produce an AP log match.");
    var otherClient = connect with { ClientMac = "00:11:22:33:44:55" };
    Require(UnifiDiagnosticTimeline.Format(selected, [selected, otherClient], [], "").Contains("CEF reconnect: not observed"),
        "Another client's connection must not be used to calculate a reconnection interval.");

    var laterConnect = connect with { EventAt = selected.EffectiveAt.AddSeconds(132.627), Message = "later connection" };
    var previousDisconnect = selected with { EventAt = selected.EffectiveAt.AddMinutes(-3) };
    var muchEarlierDisconnect = selected with { EventAt = selected.EffectiveAt.AddHours(-2) };
    var olderDisconnect = selected with { EventAt = selected.EffectiveAt.AddHours(-25) };
    var futureDisconnect = selected with { EventAt = selected.EffectiveAt.AddMinutes(3) };
    var noReason = selected with { Reason = "", Signal = "-87" };
    var summary = UnifiDiagnosticTimeline.Format(noReason,
        [noReason, laterConnect, previousDisconnect, muchEarlierDisconnect, olderDisconnect, futureDisconnect],
        [multiple!, otherAp], "");
    Require(summary.Contains("Disconnect reason: not reported") && summary.Contains("Signal: -87 dBm") &&
            summary.Contains("connection appeared 132.627 seconds later") &&
            summary.Contains("3 CEF disconnect event(s)") && summary.Contains("2 in the preceding 5 minutes") &&
            summary.Contains("No completed WPA pairwise handshake observed") &&
            summary.Contains("through later connection or AP evidence") &&
            summary.Contains($"{laterConnect.EffectiveAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  CEF") &&
            summary.Contains("AP could not be matched uniquely"),
        "The summary must distinguish missing evidence, event gap, historical counts and an extended timeline.");
    var disconnectForTimeline = noReason with { AccessPoint = "Example AP", Signal = "-78", Message = "original disconnect details" };
    var connectionForTimeline = connect with { AccessPoint = "Example AP", Signal = "-72", Reason = "",
        Message = "original connection details" };
    var otherEvent = noReason with { Name = "WiFi Client Roamed", EventAt = selected.EffectiveAt.AddSeconds(3),
        Message = "roaming details" };
    var timelineText = UnifiDiagnosticTimeline.Format(disconnectForTimeline,
        [connectionForTimeline, otherEvent, disconnectForTimeline], [], "10.0.0.2");
    var timelineOnly = timelineText[timelineText.IndexOf("Timeline (", StringComparison.Ordinal)..];
    var disconnectLine = $"{disconnectForTimeline.EffectiveAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  CEF ({disconnectForTimeline.TimeSource}) Disconnected | AP: Example AP | Signal: -78 dBm";
    var connectionLine = $"{connectionForTimeline.EffectiveAt.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}  CEF ({connectionForTimeline.TimeSource}) Connected | AP: Example AP | Signal: -72 dBm";
    Require(timelineText.Contains("AP logs: none retained for this client or AP in the time window.") &&
            timelineText.Contains(disconnectLine) && timelineText.Contains(connectionLine) &&
            timelineText.IndexOf(disconnectLine, StringComparison.Ordinal) < timelineText.IndexOf(connectionLine, StringComparison.Ordinal) &&
            timelineText.Contains("WiFi Client Roamed | Signal: -87 dBm | Details: roaming details") &&
            !timelineText.Contains("original disconnect details") && !timelineText.Contains("original connection details") &&
            !timelineOnly.Contains("reason: not reported", StringComparison.OrdinalIgnoreCase),
        "Compact timeline entries must show chronological events and reported facts without repeated messages or missing reasons.");
    var expandedTimeline = UnifiEventDetailsFormatter.Format(disconnectForTimeline,
        [disconnectForTimeline, connectionForTimeline], [], "10.0.0.2", showDetailedFields: true);
    Require(expandedTimeline.Contains("Details: original connection details"),
        "The full event view must retain original nearby connection messages.");
    var interruptedDisconnect = selected with { EventAt = selected.EffectiveAt.AddMinutes(1) };
    var interrupted = UnifiDiagnosticTimeline.Format(noReason, [noReason, interruptedDisconnect, laterConnect], [], "");
    Require(interrupted.Contains("another disconnect was recorded before a connection"),
        "A later connection must not be attributed across an intervening disconnect.");
    var unknownReason = UnifiDiagnosticTimeline.Format(noReason with { Reason = "999" }, [noReason], [], "");
    Require(unknownReason.Contains("code 999 (CEF; no explanation available)"),
        "Unknown reason codes must not be assigned an invented meaning.");
    var otherClientAp = handshake! with { ClientMac = "11:22:33:44:55:66" };
    var ambiguousAp = handshake with { ClientMac = "ambiguous" };
    var apWide = handshake with { ClientMac = "" };
    var noAuth = UnifiDiagnosticTimeline.Format(noReason, [noReason], [otherClientAp, ambiguousAp, apWide], "10.0.0.2");
    Require(noAuth.Contains("No completed WPA pairwise handshake observed") && noAuth.Contains("AP-wide context"),
        "Other-client, ambiguous and AP-wide logs must not be attributed as client authentication.");
    var completed = handshake with { RawLine = "hostapd: AA:BB:CC:DD:EE:FF WPA: pairwise key handshake completed" };
    var failed = handshake with { RawLine = "hostapd: AA:BB:CC:DD:EE:FF WPA: 4-way handshake failed" };
    var results = UnifiDiagnosticTimeline.Format(noReason, [noReason], [failed, completed], "10.0.0.2");
    Require(results.Contains("pairwise key handshake completed") && results.Contains("WPA 4-way handshake failed"),
        "Explicit client WPA successes and failures must both be reported.");
    var pending = handshake with { RawLine = "hostapd: AA:BB:CC:DD:EE:FF WPA: handshake not completed" };
    Require(UnifiDiagnosticTimeline.Format(noReason, [noReason], [pending], "10.0.0.2")
            .Contains("No completed WPA pairwise handshake observed"),
        "A WPA handshake that has not completed must not be reported as a successful result.");
    var association = apEvent! with { EventAt = selected.EffectiveAt.AddSeconds(2),
        RawLine = "hostapd: wlan0: STA aa:bb:cc:dd:ee:ff IEEE 802.11: associated (aid 1)" };
    var pairwise = association with { EventAt = selected.EffectiveAt.AddSeconds(3),
        RawLine = "hostapd: wlan0: STA aa:bb:cc:dd:ee:ff WPA: pairwise key handshake completed (RSN)" };
    var recoveryNow = selected.EffectiveAt.AddMinutes(20);
    var noRecovery = UnifiRecoveryAssessment.Evaluate(selected, [selected], [], [], recoveryNow);
    Require(noRecovery.Recovery == "Recovery unverified" && noRecovery.Association == "No association observed within 10 minutes" &&
            noRecovery.EmbedCommunication == "No manual swipe recorded",
        "Missing CEF or AP evidence must not imply that the reader is offline.");
    var cefRecovery = UnifiRecoveryAssessment.Evaluate(selected, [selected, connect], [], [], recoveryNow);
    Require(cefRecovery.Recovery == "Recovery unverified" && cefRecovery.Association.Contains("CEF connection observed"),
        "A CEF connection must be reported separately without inventing AP or WPA evidence.");
    var apRecovery = UnifiRecoveryAssessment.Evaluate(selected, [selected], [association, pairwise], [], recoveryNow);
    Require(apRecovery.Recovery.StartsWith("Recovered") && apRecovery.Association.Contains("AP association observed") &&
            apRecovery.Authentication.Contains("WPA pairwise handshake completed") &&
            apRecovery.Recovery.Contains("current state unverified"),
        "Recovery requires client-specific AP association and a completed pairwise handshake.");
    Require(UnifiRecoveryAssessment.Evaluate(selected, [selected], [pairwise], [], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected], [association, pairwise with { AccessPointIp = "10.0.0.3" }], [], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected], [association with { ClientMac = "ambiguous" }, pairwise], [], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected, selected with { EventAt = selected.EffectiveAt.AddSeconds(2.5) }], [association, pairwise], [], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected with { EventAt = null }, [selected], [association, pairwise], [], recoveryNow)
                .Association.Contains("receipt-time fallback"),
        "A handshake alone, different APs or receipt-time fallback must not establish recovery.");
    var laterApDisconnect = association with { EventAt = selected.EffectiveAt.AddSeconds(4),
        RawLine = "hostapd: wlan0: STA aa:bb:cc:dd:ee:ff IEEE 802.11: disassociated" };
    Require(UnifiRecoveryAssessment.Evaluate(selected, [selected], [association, pairwise, laterApDisconnect], [], recoveryNow)
            .Recovery == "Recovery unverified",
        "A later AP disconnect must not leave the reader marked recovered.");
    var laterFailure = pairwise with { EventAt = selected.EffectiveAt.AddSeconds(4),
        RawLine = "hostapd: wlan0: STA aa:bb:cc:dd:ee:ff WPA: 4-way handshake failed" };
    var failedAfterRecovery = UnifiRecoveryAssessment.Evaluate(selected, [selected],
        [association, pairwise, laterFailure], [], recoveryNow);
    Require(failedAfterRecovery.Recovery == "Recovery unverified" && failedAfterRecovery.Authentication.Contains("failed") &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected],
                [association, pairwise, laterFailure, pairwise with { EventAt = selected.EffectiveAt.AddSeconds(5) }],
                [], recoveryNow).Recovery.StartsWith("Recovered"),
        "A later WPA failure must supersede recovery, but a subsequent successful handshake can restore it.");
    var recentSelected = selected with { EventAt = DateTimeOffset.UtcNow.AddMinutes(-8) };
    var roamingAssociation = association with { EventAt = recentSelected.EffectiveAt.AddMinutes(3), AccessPointIp = "10.0.0.3" };
    var roamingPairwise = pairwise with { EventAt = recentSelected.EffectiveAt.AddMinutes(4), AccessPointIp = "10.0.0.3" };
    var missingCef = UnifiDiagnosticTimeline.Format(recentSelected, [recentSelected],
        [roamingAssociation, roamingPairwise], "10.0.0.2");
    Require(missingCef.Contains("Connection recovery: Recovered") &&
            missingCef.Contains("CEF reconnect: not observed") &&
            missingCef.Contains("AP association observed") &&
            missingCef.Contains("WPA pairwise handshake completed") &&
            missingCef.Contains("AP 10.0.0.3 hostapd") &&
            missingCef.Contains("through later connection or AP evidence"),
        "Recovery on another collected AP must be visible even when the CEF reconnect is missing and AP evidence is after two minutes.");
    var manualSwipe = new UnifiManualSwipeResult(selected.ClientMac, selected.EffectiveAt, selected.RawCef,
        selected.EffectiveAt.AddSeconds(5));
    var manualRecovery = UnifiRecoveryAssessment.Evaluate(selected, [selected], [], [manualSwipe], recoveryNow);
    Require(manualRecovery.Recovery.StartsWith("Operational") &&
            manualRecovery.EmbedCommunication.Contains("reported manually") &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected], [laterApDisconnect with
                { EventAt = manualSwipe.TestedAt.AddSeconds(1) }], [manualSwipe], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected], [laterApDisconnect], [manualSwipe], recoveryNow)
                .EmbedCommunication.Contains("another disconnect was observed before this test") &&
            UnifiRecoveryAssessment.Evaluate(selected, [selected],
                [laterApDisconnect with { EventAt = selected.EffectiveAt.AddSeconds(1) }, association, pairwise],
                [manualSwipe], recoveryNow).Recovery == "Recovery unverified" &&
            UnifiRecoveryAssessment.Evaluate(selected with { RawCef = "another event" }, [selected], [], [manualSwipe], recoveryNow)
                .Recovery == "Recovery unverified",
        "Manual swipe results must be event-specific, timestamped and superseded by later disconnects.");
    Require(UnifiDiagnosticTimeline.ResolveAccessPointIp(detailed!, []) == "10.0.0.2" &&
            UnifiDiagnosticTimeline.ResolveAccessPointIp(detailed!, [("10.0.0.2", "Games AP")]) == "10.0.0.2" &&
            UnifiDiagnosticTimeline.ResolveAccessPointIp(detailed!, [("10.0.0.3", "Games AP")]) == "" &&
            UnifiDiagnosticTimeline.ResolveAccessPointIp(selected with { RawCef = "", AccessPoint = "Shared AP" },
                [("10.0.0.2", "Shared AP"), ("10.0.0.3", "Shared AP")]) == "",
        "CEF AP addresses should be used only when explicit and listed identities do not conflict.");

    var directory = Path.Combine(Path.GetTempPath(), $"embed-network-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(directory);
    var path = Path.Combine(directory, "history.json");
    var exportPath = Path.Combine(directory, "events.csv");
    try
    {
        var store = new NetworkEventHistoryStore(path);
        File.WriteAllText(path, "{\"SaveHistory\":true,\"Events\":[]}");
        Require(store.Load().ApEvents.Count == 0 && store.Load().ManualSwipeResults.Count == 0,
            "Existing history files must remain readable without manual results.");
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            SaveHistory = true,
            Events = new[] { new { selected.ReceivedAt, selected.Name, selected.ClientMac, selected.AccessPoint,
                selected.Signal, selected.Reason, selected.Message, selected.RawCef, selected.ClientIp,
                selected.DeviceIp, selected.DeviceName, selected.HasClientIdentity } }
        }));
        Require(store.Load().Events.Single().TimeSource.Contains("fallback"),
            "Legacy saved events must retain their receipt-time fallback.");
        var oldSample = (sample ?? throw new Exception("Missing sample event.")) with
            { EventAt = null, EventTimeSource = "" };
        store.Save(true, [oldSample]);
        var restoredSample = store.Load().Events.Single();
        Require(restoredSample.EventAt == DateTimeOffset.Parse(sampleUtc) &&
                restoredSample.TimeSource == "UNIFIutcTime" && restoredSample.RawCef == oldSample.RawCef,
            "Previously saved raw UniFi events must recover a valid reported UTC time.");
        store.Save(true, [selected], [apEvent!], [manualSwipe]);
        var saved = store.Load();
        Require(saved.Events.Single().EventAt == selected.EventAt &&
                saved.Events.Single().SyslogPrefix == selected.SyslogPrefix &&
                saved.ApEvents.Single().RawLine == logLine && saved.ManualSwipeResults.Single() == manualSwipe,
            "CEF, AP evidence and manually reported swipe results must survive history persistence.");
        NetworkEventHistoryStore.Export(exportPath, [selected]);
        var export = File.ReadAllLines(exportPath);
        Require(export.Length == 2 && export[0].StartsWith("Received (local),Event,Client MAC,") &&
                export[0].EndsWith(",Event time,Time source") && export[1].Contains("year inferred"),
            "CSV export must preserve existing columns and add the event time and its source.");
    }
    finally
    {
        if (File.Exists(path)) File.Delete(path);
        if (File.Exists(exportPath)) File.Delete(exportPath);
        Directory.Delete(directory);
    }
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
