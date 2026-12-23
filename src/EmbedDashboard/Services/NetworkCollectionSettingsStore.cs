using System.IO;
using System.Text.Json;

namespace EmbedDashboard.Services;

internal sealed class NetworkCollectionSettings
{
    public string BindAddress { get; set; } = "0.0.0.0";
    public string SenderAddress { get; set; } = "";
    public int Port { get; set; } = 5514;
    public bool AutoStart { get; set; }
    public string SyslogTimezone { get; set; } = "Pacific Standard Time";
}

internal sealed class NetworkCollectionSettingsStore
{
    private readonly string _path;

    public NetworkCollectionSettingsStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED", "ServicesDashboard", "network-collection-settings.json"))
    {
    }

    internal NetworkCollectionSettingsStore(string path) => _path = path;

    public NetworkCollectionSettings? Load()
    {
        string json;
        try
        {
            json = File.ReadAllText(_path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }

        return JsonSerializer.Deserialize<NetworkCollectionSettings>(json,
                   new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
               ?? throw new InvalidDataException("Network collection settings are empty.");
    }

    public void Save(NetworkCollectionSettings settings)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the network collection settings directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
    }
}
