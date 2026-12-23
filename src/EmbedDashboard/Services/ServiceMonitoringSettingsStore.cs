using System.IO;
using System.Text.Json;

namespace EmbedDashboard.Services;

public sealed class ServiceMonitoringSettingsStore
{
    private readonly string _path;

    public ServiceMonitoringSettingsStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED", "ServicesDashboard", "service-monitoring.json"))
    {
    }

    public ServiceMonitoringSettingsStore(string path) => _path = path;

    public HashSet<string> Load()
    {
        if (!File.Exists(_path))
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        var names = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_path))
            ?? throw new InvalidDataException("Service monitoring settings are empty.");
        if (names.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("Service monitoring settings contain an invalid service name.");
        }

        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    public void Save(IEnumerable<string> disabledNames)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the service monitoring settings directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".service-monitoring-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(
                disabledNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase),
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
