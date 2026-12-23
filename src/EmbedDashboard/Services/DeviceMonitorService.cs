using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EmbedDashboard.Services;

public sealed record DeviceProbe(string Name, string ResolvedIp, bool Ping, bool Rdp, string Detail);

public sealed class DeviceMonitorService
{
    public static bool IsValidName(string value) =>
        value.Length is > 0 and <= 253 &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    public async Task<IReadOnlyList<DeviceProbe>> CheckAsync(
        IReadOnlyList<(string Name, string LastKnownIp)> targets, CancellationToken cancellationToken = default)
    {
        using var limit = new SemaphoreSlim(32);
        var tasks = targets.Select(async target =>
        {
            await limit.WaitAsync(cancellationToken).ConfigureAwait(false);
            try { return await ProbeAsync(target.Name, target.LastKnownIp, cancellationToken).ConfigureAwait(false); }
            finally { limit.Release(); }
        });
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private static async Task<DeviceProbe> ProbeAsync(string name, string lastKnownIp, CancellationToken token)
    {
        var resolved = "";
        var dnsDetail = "";
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, token)
                .WaitAsync(TimeSpan.FromSeconds(4), token).ConfigureAwait(false);
            resolved = addresses.FirstOrDefault()?.ToString() ?? "";
        }
        catch (Exception exception) when (exception is SocketException or TimeoutException)
        {
            dnsDetail = exception.Message;
        }
        var ip = resolved.Length > 0 ? resolved : lastKnownIp;
        if (ip.Length == 0) return new(name, resolved, false, false, $"Name did not resolve. {dnsDetail}".Trim());

        using var ping = new Ping();
        using var tcp = new TcpClient(AddressFamily.InterNetwork);
        async Task<bool> PingAsync()
        {
            try { return (await ping.SendPingAsync(ip, 1500).WaitAsync(token).ConfigureAwait(false)).Status == IPStatus.Success; }
            catch (Exception exception) when (exception is PingException or SocketException) { return false; }
        }
        async Task<bool> RdpAsync()
        {
            try
            {
                await tcp.ConnectAsync(ip, 3389, token).AsTask().WaitAsync(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
                return true;
            }
            catch (Exception exception) when (exception is SocketException or TimeoutException) { return false; }
        }
        var pingTask = PingAsync();
        var rdpTask = RdpAsync();
        await Task.WhenAll(pingTask, rdpTask).ConfigureAwait(false);
        return new DeviceProbe(name, resolved, pingTask.Result, rdpTask.Result,
            resolved.Length == 0 ? $"Name did not resolve; checked last known IP {ip}. {dnsDetail}".Trim()
                : rdpTask.Result ? pingTask.Result ? "Ping and RDP OK" : "RDP OK (ping blocked)"
                : pingTask.Result ? "Ping OK; RDP port 3389 did not answer" : $"No reply from {ip}");
    }

    public static string Status(DeviceProbe result, string lastKnownIp) =>
        result.ResolvedIp.Length == 0 && lastKnownIp.Length == 0 ? "Unresolved" :
        result.ResolvedIp.Length == 0 ? result.Ping || result.Rdp ? "Online (no DNS)" : "Offline" :
        result.Rdp ? "Online" : result.Ping ? "Online (no RDP)" : "Offline";
}
