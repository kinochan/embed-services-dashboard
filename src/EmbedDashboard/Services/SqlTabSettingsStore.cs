using System.IO;
using System.Text.Json;

namespace EmbedDashboard.Services;

public sealed class SqlTabSettingsStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED",
        "ServicesDashboard",
        "sql-settings.json");

    public SqlTabSettings Load()
    {
        if (File.Exists(_path))
        {
            return JsonSerializer.Deserialize<SqlTabSettings>(
                       File.ReadAllText(_path),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? new SqlTabSettings();
        }

        return LoadLegacySettings();
    }

    public void Save(SqlTabSettings settings)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the SQL settings directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }

    private static SqlTabSettings LoadLegacySettings()
    {
        var settings = new SqlTabSettings();
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var legacyPath = Path.Combine(programFilesX86, "ECS7", "config.json");
        if (!File.Exists(legacyPath))
        {
            return settings;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(legacyPath));
        var root = document.RootElement;
        if (root.TryGetProperty("SqlServer", out var sqlServer) &&
            sqlServer.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(sqlServer.GetString()))
        {
            settings.Server = sqlServer.GetString()!.Trim();
        }

        if (root.TryGetProperty("SqlMaintenance", out var maintenance) &&
            maintenance.ValueKind == JsonValueKind.Object)
        {
            ReadString(maintenance, "LogicalLogName", value => settings.Maintenance.LogicalLogName = value);
            ReadInt(maintenance, "ShrinkTargetMB", value => settings.Maintenance.ShrinkTargetMb = value);
            ReadInt(maintenance, "GrowthMB", value => settings.Maintenance.GrowthMb = value);
            ReadString(maintenance, "BackupDirectory", value => settings.Maintenance.BackupDirectory = value);
        }

        if (root.TryGetProperty("Shrink", out var shrink) &&
            shrink.ValueKind == JsonValueKind.Object)
        {
            ReadInt(shrink, "FullBackupMin", value => settings.Maintenance.FullBackupMaxAgeMinutes = value);
        }

        return settings;
    }

    private static void ReadString(JsonElement element, string propertyName, Action<string> assign)
    {
        if (element.TryGetProperty(propertyName, out var property) &&
            property.ValueKind == JsonValueKind.String &&
            property.GetString() is { } value)
        {
            assign(value);
        }
    }

    private static void ReadInt(JsonElement element, string propertyName, Action<int> assign)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return;
        }

        if (property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out var number))
        {
            assign(number);
        }
        else if (property.ValueKind == JsonValueKind.String &&
                 int.TryParse(property.GetString(), out number))
        {
            assign(number);
        }
    }
}
