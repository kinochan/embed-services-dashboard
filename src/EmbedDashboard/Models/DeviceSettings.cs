namespace EmbedDashboard.Models;

public sealed class DeviceSettings
{
    public int DeviceSeconds { get; set; } = 60;
    public List<SavedDevice> Devices { get; set; } = [];
}

public sealed record SavedDevice(string Name, string LastKnownIP, string LastSeen);
