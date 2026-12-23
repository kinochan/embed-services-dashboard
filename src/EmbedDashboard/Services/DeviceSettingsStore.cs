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
        var text = File.ReadAllText(path);
        var settings = JsonSerializer.Deserialize<DeviceSettings>(text, Options)
            ?? throw new InvalidDataException("Device settings are empty.");
        if (path == _path && File.Exists(_legacyPath))
        {
            using var current = JsonDocument.Parse(text);
            using var legacy = JsonDocument.Parse(File.ReadAllText(_legacyPath));
            if (!current.RootElement.TryGetProperty("Software", out _) &&
                legacy.RootElement.TryGetProperty("Software", out var software))
                settings.Software = JsonSerializer.Deserialize<SoftwareSettings>(software.GetRawText(), Options) ?? new();
            if (!current.RootElement.TryGetProperty("IgnoredHosts", out _) &&
                legacy.RootElement.TryGetProperty("IgnoredHosts", out var ignored))
                settings.IgnoredHosts = JsonSerializer.Deserialize<List<string>>(ignored.GetRawText(), Options) ?? [];
            if (!current.RootElement.TryGetProperty("AutoAddDiscovered", out _) &&
                legacy.RootElement.TryGetProperty("AutoAddDiscovered", out var autoAdd) &&
                autoAdd.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.AutoAddDiscovered = autoAdd.GetBoolean();
            if (!current.RootElement.TryGetProperty("Snapshot", out _) &&
                legacy.RootElement.TryGetProperty("Snapshot", out var snapshot))
                settings.Snapshot = JsonSerializer.Deserialize<SnapshotSettings>(snapshot.GetRawText(), Options) ?? new();
            if (!current.RootElement.TryGetProperty("StationType", out _) &&
                legacy.RootElement.TryGetProperty("StationType", out var stationType) && stationType.ValueKind == JsonValueKind.String)
                settings.StationType = stationType.GetString() ?? "Auto";
        }
        if (settings.DeviceSeconds is < 30 or > 3600 || settings.Devices is null || settings.IgnoredHosts is null ||
            settings.Software is null || settings.Software.Packages is null || settings.Snapshot is null ||
            settings.Snapshot.StationLogs is < 1 or > 10 || settings.Snapshot.KeepCount is < 1 or > 100 ||
            settings.Snapshot.MaxAgeDays is < 0 or > 365 || settings.StationType is not ("Auto" or "Kiosk" or "RedPOS" or "RedPro"))
            throw new InvalidDataException("Invalid saved device settings.");
        return settings;
    }

    public void Save(DeviceSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, Options));
    }
}
