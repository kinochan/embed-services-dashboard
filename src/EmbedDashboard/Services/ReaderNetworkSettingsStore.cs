using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class ReaderNetworkSettingsStore
{
    private const string ApiKeyEntropy = "EMBED Services Dashboard UniFi API key";
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED",
        "ServicesDashboard",
        "reader-network-settings.json");

    public ReaderNetworkSettings Load()
    {
        if (File.Exists(_path))
        {
            var settings = JsonSerializer.Deserialize<ReaderNetworkSettings>(
                               File.ReadAllText(_path),
                               new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                           ?? new ReaderNetworkSettings();
            settings.KnownAccessPoints ??= [];
            return settings;
        }

        return LoadLegacySettings();
    }

    public void Save(ReaderNetworkSettings settings)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the reader network settings directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true
        }));
    }

    public static string EncryptApiKey(string apiKey)
    {
        var clearBytes = Encoding.UTF8.GetBytes(apiKey);
        try
        {
            return Convert.ToBase64String(ProtectedData.Protect(
                clearBytes,
                Encoding.UTF8.GetBytes(ApiKeyEntropy),
                DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
        }
    }

    public static string DecryptApiKey(string encryptedApiKey)
    {
        var encryptedBytes = Convert.FromBase64String(encryptedApiKey);
        var clearBytes = ProtectedData.Unprotect(
            encryptedBytes,
            Encoding.UTF8.GetBytes(ApiKeyEntropy),
            DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(clearBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clearBytes);
        }
    }

    private static ReaderNetworkSettings LoadLegacySettings()
    {
        var settings = new ReaderNetworkSettings();
        var legacyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "ECS7",
            "config.json");
        if (!File.Exists(legacyPath))
        {
            return settings;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(legacyPath));
        var root = document.RootElement;
        if (root.TryGetProperty("Unifi", out var unifi) && unifi.ValueKind == JsonValueKind.Object)
        {
            ReadString(unifi, "CertificateOrigin", value => settings.CertificateOrigin = value);
            ReadString(unifi, "CertificateSha256", value => settings.CertificateSha256 = value);
            settings.NeedsApiKeyReentry =
                unifi.TryGetProperty("ApiKeyEnc", out var encryptedKey) &&
                encryptedKey.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(encryptedKey.GetString());
        }

        if (root.TryGetProperty("AccessPoints", out var accessPoints) &&
            accessPoints.ValueKind == JsonValueKind.Object)
        {
            ReadString(accessPoints, "RangeStart", value => settings.RangeStart = value);
            ReadString(accessPoints, "RangeEnd", value => settings.RangeEnd = value);
            ReadString(accessPoints, "UnifiUrl", value => settings.UnifiAddress = value);
            if (string.Equals(
                    settings.UnifiAddress.TrimEnd('/'),
                    "https://unifi.ui.com",
                    StringComparison.OrdinalIgnoreCase))
            {
                settings.UnifiAddress = "https://localhost:8443";
            }
            if (accessPoints.TryGetProperty("PingSecs", out var pingSeconds) &&
                TryReadInt(pingSeconds, out var seconds) &&
                seconds is >= 15 and <= 3600)
            {
                settings.PingSeconds = seconds;
            }

            if (accessPoints.TryGetProperty("Known", out var known) &&
                known.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in known.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var ip = ReadString(item, "Ip");
                    if (string.IsNullOrWhiteSpace(ip))
                    {
                        continue;
                    }

                    settings.KnownAccessPoints.Add(new SavedAccessPoint(
                        ip,
                        ReadString(item, "Name"),
                        ReadString(item, "LastSeen")));
                }
            }
        }

        return settings;
    }

    private static string ReadString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.String
            ? property.GetString() ?? string.Empty
            : string.Empty;
    }

    private static void ReadString(JsonElement element, string propertyName, Action<string> assign)
    {
        var value = ReadString(element, propertyName);
        if (value.Length > 0)
        {
            assign(value);
        }
    }

    private static bool TryReadInt(JsonElement element, out int value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value))
        {
            return true;
        }

        return element.ValueKind == JsonValueKind.String &&
               int.TryParse(element.GetString(), out value);
    }
}
