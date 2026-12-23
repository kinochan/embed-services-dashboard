using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EmbedDashboard.Services;

public sealed record PingResult(string Ip, bool Online, long? RoundtripMilliseconds, string HostName);

public sealed class PingMonitorService
{
    private const int MaximumConcurrentPings = 32;

    public async Task<IReadOnlyList<PingResult>> PingAsync(
        IEnumerable<string> addresses,
        bool lookupNames,
        CancellationToken cancellationToken = default)
    {
        using var semaphore = new SemaphoreSlim(MaximumConcurrentPings);
        var results = new ConcurrentBag<PingResult>();
        var tasks = addresses.Distinct(StringComparer.OrdinalIgnoreCase).Select(async address =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var ping = new Ping();
                var response = await ping.SendPingAsync(address, 1500)
                    .WaitAsync(cancellationToken)
                    .ConfigureAwait(false);
                var online = response.Status == IPStatus.Success;
                var hostName = string.Empty;
                if (online && lookupNames)
                {
                    try
                    {
                        var hostEntry = await Dns.GetHostEntryAsync(address, cancellationToken)
                            .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken)
                            .ConfigureAwait(false);
                        if (!string.Equals(hostEntry.HostName, address, StringComparison.OrdinalIgnoreCase))
                        {
                            hostName = hostEntry.HostName;
                        }
                    }
                    catch (Exception exception) when (exception is SocketException or TimeoutException or OperationCanceledException)
                    {
                        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                    }
                }

                results.Add(new PingResult(
                    address,
                    online,
                    online ? response.RoundtripTime : null,
                    hostName));
            }
            catch (Exception exception) when (exception is PingException or SocketException or InvalidOperationException)
            {
                results.Add(new PingResult(address, false, null, string.Empty));
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.OrderBy(result => result.Ip, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static IReadOnlyList<string> GetIpv4Range(string start, string end)
    {
        if (!IPAddress.TryParse(start, out var first) ||
            first.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            !IPAddress.TryParse(end, out var last) ||
            last.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            throw new ArgumentException("Enter two valid IPv4 addresses for the scan range.");
        }

        var firstNumber = ToNumber(first);
        var lastNumber = ToNumber(last);
        if (lastNumber < firstNumber)
        {
            throw new ArgumentException("The end address must be after the start address.");
        }

        if (lastNumber - firstNumber >= 1024)
        {
            throw new ArgumentException("The scan range is limited to 1,024 addresses.");
        }

        var result = new string[checked((int)(lastNumber - firstNumber + 1))];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = FromNumber(firstNumber + (uint)index);
        }

        return result;
    }

    public static bool IsCanonicalIpv4(string value)
    {
        return IPAddress.TryParse(value, out var address) &&
               address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
               string.Equals(address.ToString(), value, StringComparison.Ordinal);
    }

    private static uint ToNumber(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return ((uint)bytes[0] << 24) |
               ((uint)bytes[1] << 16) |
               ((uint)bytes[2] << 8) |
               bytes[3];
    }

    private static string FromNumber(uint number) =>
        $"{(number >> 24) & 255}.{(number >> 16) & 255}.{(number >> 8) & 255}.{number & 255}";
}
