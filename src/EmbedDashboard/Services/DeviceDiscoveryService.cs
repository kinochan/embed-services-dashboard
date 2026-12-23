using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EmbedDashboard.Services;

public sealed record DiscoveredDevice(string Ip, string HostName, bool RdpOpen);
public sealed record DeviceDiscoveryResult(IReadOnlyList<string> Networks, IReadOnlyList<DiscoveredDevice> Devices, bool Truncated);

public sealed class DeviceDiscoveryService
{
    public async Task<DeviceDiscoveryResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        var local = new List<(IPAddress Address, int Prefix)>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var ip = address.Address.ToString();
                if (ip.StartsWith("169.254.", StringComparison.Ordinal) || ip.StartsWith("127.", StringComparison.Ordinal)) continue;
                local.Add((address.Address, address.PrefixLength));
            }
        }
        var (networkNames, addresses, truncated) = Plan(local);
        var monitor = new DeviceMonitorService();
        var probes = await monitor.CheckAsync(addresses.Select(ip => (ip, "")).ToArray(), cancellationToken).ConfigureAwait(false);
        using var limit = new SemaphoreSlim(32);
        var tasks = probes.Where(probe => probe.Ping || probe.Rdp).Select(async probe =>
        {
            await limit.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var name = "";
                try
                {
                    var host = await Dns.GetHostEntryAsync(probe.Name, cancellationToken)
                        .WaitAsync(TimeSpan.FromSeconds(4), cancellationToken).ConfigureAwait(false);
                    if (!string.Equals(host.HostName, probe.Name, StringComparison.OrdinalIgnoreCase)) name = host.HostName;
                }
                catch (Exception exception) when (exception is SocketException or TimeoutException) { }
                return new DiscoveredDevice(probe.Name, name, probe.Rdp);
            }
            finally { limit.Release(); }
        });
        var devices = await Task.WhenAll(tasks).ConfigureAwait(false);
        return new DeviceDiscoveryResult(networkNames, devices.OrderBy(device => ToNumber(IPAddress.Parse(device.Ip))).ToArray(), truncated);
    }

    internal static (IReadOnlyList<string> Networks, IReadOnlyList<string> Addresses, bool Truncated) Plan(
        IEnumerable<(IPAddress Address, int Prefix)> localAddresses)
    {
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var networks = new HashSet<(uint Network, int Prefix)>();
        foreach (var (address, prefixLength) in localAddresses)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork || prefixLength is < 0 or > 32)
                throw new ArgumentException("Invalid local IPv4 network.");
            own.Add(address.ToString());
            var prefix = Math.Max(prefixLength, 24);
            if (prefix > 30) continue;
            var number = ToNumber(address);
            var mask = uint.MaxValue << (32 - prefix);
            networks.Add((number & mask, prefix));
        }
        if (networks.Count == 0) throw new InvalidOperationException("No eligible local IPv4 networks were found.");
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var truncated = false;
        foreach (var (network, prefix) in networks.OrderBy(item => item.Network).ThenBy(item => item.Prefix))
        {
            var size = 1u << (32 - prefix);
            for (var index = 1u; index < size - 1; index++)
            {
                var ip = FromNumber(network + index);
                if (own.Contains(ip) || addresses.Contains(ip)) continue;
                if (addresses.Count == 1020) { truncated = true; break; }
                addresses.Add(ip);
            }
        }
        return (networks.OrderBy(item => item.Network).Select(item => $"{FromNumber(item.Network)}/{item.Prefix}").ToArray(),
            addresses.ToArray(), truncated);
    }

    private static uint ToNumber(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3];
    }
    private static string FromNumber(uint number) => $"{number >> 24}.{number >> 16 & 255}.{number >> 8 & 255}.{number & 255}";
}
