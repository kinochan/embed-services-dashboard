using System.Net;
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
        return Ok("""{"totalCount":2,"data":[{"features":["accessPoint"],"id":"AP_ID","ipAddress":"10.0.0.2","name":"Lobby","model":"U6","state":"ONLINE"}]}""".Replace("AP_ID", ap));
    if (path.EndsWith("/devices?offset=1&limit=200"))
        return Ok("""{"totalCount":2,"data":[{"features":["switching"]}]}""");
    if (path.Contains("/wifi/broadcasts?"))
        return Ok("""{"totalCount":2,"data":[{"enabled":true,"name":"Guests","broadcastingFrequenciesGHz":[2.4,5],"network":{"type":"SPECIFIC","networkId":"NETWORK_ID"}},{"enabled":true,"name":"Scoped","broadcastingDeviceFilter":{"type":"DEVICE_TAGS"}}]}""".Replace("NETWORK_ID", network));
    if (path.Contains("/networks?"))
        return new HttpResponseMessage(HttpStatusCode.Forbidden);
    if (path.EndsWith("/statistics/latest"))
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    if (path.EndsWith($"/devices/{ap}"))
        return Ok("""{"interfaces":{"radios":[{"frequencyGHz":2.4,"channel":6,"channelWidthMHz":20,"txPowerMode":"AUTO"},{"frequencyGHz":5,"channel":36,"channelWidthMHz":80,"txPowerMode":"HIGH"}]}}""");
    throw new Exception($"Unexpected request {path}");
}));

var result = await service.GetAccessPointsAsync(client, baseUri, site,
    PingMonitorService.GetIpv4Range("10.0.0.1", "10.0.0.3").ToHashSet());
Require(result.Devices.Count == 1, "Only access points should be returned.");
var device = result.Devices[0];
Require(device.Radio24.Contains("Ch 6") && device.Radio5.Contains("Ch 36"), "Radio bands were not parsed.");
Require(device.Networks.Contains("Guests (2.4/5 GHz; VLAN N/A)") &&
        device.Networks.Contains("tag/unknown scope not resolved") &&
        !device.Networks.Contains("Scoped"), "Partial VLAN and scoped SSID handling failed.");
Require(device.Uptime == "N/A" && result.Warnings.Count == 2, "Optional failures must be reported.");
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

Console.WriteLine("UniFi AP tests passed.");

static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };
static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(respond(request));
}
