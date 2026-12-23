namespace EmbedDashboard.Models;

public sealed class ReaderNetworkSettings
{
    public string EncryptedApiKey { get; set; } = string.Empty;
    public string CertificateOrigin { get; set; } = string.Empty;
    public string CertificateSha256 { get; set; } = string.Empty;
    public bool NeedsApiKeyReentry { get; set; }
    public string RangeStart { get; set; } = "10.10.8.2";
    public string RangeEnd { get; set; } = "10.10.8.254";
    public int PingSeconds { get; set; } = 60;
    public string UnifiAddress { get; set; } = "https://localhost:8443";
    public List<SavedAccessPoint> KnownAccessPoints { get; set; } = [];
}

public sealed record SavedAccessPoint(string Ip, string Name, string LastSeen, bool IsManuallyAdded = false);
