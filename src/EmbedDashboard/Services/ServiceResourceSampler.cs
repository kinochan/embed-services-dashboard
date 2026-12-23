using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;

namespace EmbedDashboard.Services;

public sealed record ServiceResourceMetrics(
    double? CpuPercent,
    double? MemoryMb,
    double? ReadMbPerSecond,
    double? WriteMbPerSecond,
    uint? ProcessId,
    string? Note);

internal sealed class ServiceResourceSampler
{
    private Dictionary<uint, ProcessSample> _previous = new();

    public IReadOnlyDictionary<string, ServiceResourceMetrics> Collect(IReadOnlySet<string> runningNames)
    {
        var result = new Dictionary<string, ServiceResourceMetrics>(StringComparer.OrdinalIgnoreCase);
        if (runningNames.Count == 0)
        {
            _previous.Clear();
            return result;
        }

        try
        {
            var servicePids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            using (var searcher = new ManagementObjectSearcher(
                "SELECT Name, ProcessId FROM Win32_Service WHERE State = 'Running'"))
            using (var services = searcher.Get())
            {
                foreach (ManagementObject service in services)
                {
                    using (service)
                    {
                        if (service["Name"] is string name && runningNames.Contains(name) &&
                            service["ProcessId"] is uint pid && pid != 0)
                        {
                            servicePids[name] = pid;
                        }
                    }
                }
            }

            var samples = new Dictionary<uint, ProcessSample>();
            var pids = servicePids.Values.Distinct().ToArray();
            if (pids.Length > 0)
            {
                var filter = string.Join(" OR ", pids.Select(pid => $"ProcessId = {pid}"));
                using var searcher = new ManagementObjectSearcher(
                    $"SELECT ProcessId, CreationDate, KernelModeTime, UserModeTime, WorkingSetSize, ReadTransferCount, WriteTransferCount FROM Win32_Process WHERE {filter}");
                using var processes = searcher.Get();
                var timestamp = Stopwatch.GetTimestamp();
                foreach (ManagementObject process in processes)
                {
                    using (process)
                    {
                        if (process["ProcessId"] is not uint pid)
                        {
                            continue;
                        }

                        var kernel = process["KernelModeTime"] as ulong?;
                        var user = process["UserModeTime"] as ulong?;
                        samples[pid] = new ProcessSample(
                            timestamp,
                            process["CreationDate"] as string,
                            kernel.HasValue && user.HasValue ? kernel.Value + user.Value : null,
                            process["WorkingSetSize"] as ulong?,
                            process["ReadTransferCount"] as ulong?,
                            process["WriteTransferCount"] as ulong?);
                    }
                }
            }

            foreach (var name in runningNames)
            {
                if (!servicePids.TryGetValue(name, out var pid) || !samples.TryGetValue(pid, out var sample))
                {
                    result[name] = new ServiceResourceMetrics(null, null, null, null, null,
                        "The service process is unavailable.");
                    continue;
                }

                _previous.TryGetValue(pid, out var previous);
                result[name] = Calculate(pid, sample, previous, Environment.ProcessorCount);
            }

            _previous = samples;
            return result;
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            _previous.Clear();
            foreach (var name in runningNames)
            {
                result[name] = new ServiceResourceMetrics(null, null, null, null, null,
                    $"Process metrics unavailable: {exception.Message}");
            }

            return result;
        }
    }

    internal static ServiceResourceMetrics Calculate(uint pid, ProcessSample current, ProcessSample? previous, int processorCount)
    {
        var elapsed = previous is null ? 0 : (current.Timestamp - previous.Timestamp) / (double)Stopwatch.Frequency;
        var comparable = previous is not null && elapsed > 0 &&
            !string.IsNullOrEmpty(current.CreationDate) && current.CreationDate == previous.CreationDate;
        double? cpu = null;
        double? read = null;
        double? write = null;
        if (comparable && previous is not null)
        {
            cpu = Rate(current.CpuTime100ns, previous.CpuTime100ns, elapsed, 10_000_000.0 * Math.Max(1, processorCount) / 100);
            read = Rate(current.ReadBytes, previous.ReadBytes, elapsed, 1_048_576);
            write = Rate(current.WriteBytes, previous.WriteBytes, elapsed, 1_048_576);
        }

        var note = comparable
            ? cpu is null || read is null || write is null || current.WorkingSetBytes is null
                ? "Some process metrics are unavailable."
                : null
            : "Rates available after the next refresh.";
        return new ServiceResourceMetrics(cpu, current.WorkingSetBytes / 1_048_576.0, read, write, pid, note);
    }

    private static double? Rate(ulong? current, ulong? previous, double elapsed, double scale) =>
        current.HasValue && previous.HasValue && current.Value >= previous.Value
            ? (current.Value - previous.Value) / elapsed / scale
            : null;
}

internal sealed record ProcessSample(
    long Timestamp,
    string? CreationDate,
    ulong? CpuTime100ns,
    ulong? WorkingSetBytes,
    ulong? ReadBytes,
    ulong? WriteBytes);
