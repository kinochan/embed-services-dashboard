using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace EmbedDashboard.Services;

internal sealed class NetworkEventHistory
{
    public bool SaveHistory { get; set; }
    public List<UnifiLogEvent> Events { get; set; } = [];
    public Guid Version { get; set; }
}

internal sealed class NetworkEventHistoryStore
{
    private readonly string _path;

    public NetworkEventHistoryStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED", "ServicesDashboard", "network-event-history.json"))
    {
    }

    internal NetworkEventHistoryStore(string path) => _path = path;

    public FileStream Acquire()
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the network event history directory.");
        Directory.CreateDirectory(directory);
        return new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public NetworkEventHistory Load()
    {
        try
        {
            using var stream = File.OpenRead(_path);
            var history = JsonSerializer.Deserialize<NetworkEventHistory>(stream)
                ?? throw new InvalidDataException("Saved network event history is empty.");
            if (history.Events is null || history.Events.Any(item => item is null ||
                    item.ReceivedAt == default || item.Name is null || item.ClientMac is null ||
                    item.AccessPoint is null || item.Signal is null || item.Reason is null ||
                    item.Message is null || item.RawCef is null || item.ClientIp is null ||
                    item.DeviceIp is null || item.DeviceName is null))
                throw new InvalidDataException("Saved network event history contains an invalid event.");
            return history;
        }
        catch (FileNotFoundException)
        {
            return new NetworkEventHistory();
        }
        catch (DirectoryNotFoundException)
        {
            return new NetworkEventHistory();
        }
    }

    public Guid Save(bool enabled, IReadOnlyCollection<UnifiLogEvent> events)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the network event history directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".network-event-history-{Guid.NewGuid():N}.tmp");
        var version = Guid.NewGuid();
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, new NetworkEventHistory { SaveHistory = enabled, Events = events.ToList(), Version = version });
            File.Move(temporaryPath, _path, overwrite: true);
            return version;
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public static void Export(string path, IEnumerable<UnifiLogEvent> events)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("Received (local),Event,Client MAC,AP / device,Signal,Reason,Details,CEF log");
        foreach (var item in events)
        {
            var fields = new[]
            {
                item.ReceivedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                item.Name, item.ClientMac, item.AccessPoint, item.Signal, item.Reason, item.Message, item.RawCef
            };
            writer.WriteLine(string.Join(",", fields.Select(HistoryStore.EscapeExportField)));
        }
    }
}
