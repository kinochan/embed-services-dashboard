using System.IO;
using System.Text.Json;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class DeviceSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
    private readonly string _path;
    private readonly string _legacyPath;

    public DeviceSettingsStore() : this(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EMBED", "ServicesDashboard", "device-settings.json"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ECS7", "config.json"))
    {
    }

    internal DeviceSettingsStore(string path, string legacyPath)
    {
        _path = path;
        _legacyPath = legacyPath;
    }

    public DeviceSettings Load()
    {
        var path = File.Exists(_path) ? _path : _legacyPath;
        if (!File.Exists(path)) return new DeviceSettings();
        var settings = JsonSerializer.Deserialize<DeviceSettings>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException("Device settings are empty.");
        if (settings.DeviceSeconds is < 30 or > 3600 || settings.Devices is null)
            throw new InvalidDataException("Invalid saved device settings.");
        return settings;
    }

    public void Save(DeviceSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, Options));
    }
}
