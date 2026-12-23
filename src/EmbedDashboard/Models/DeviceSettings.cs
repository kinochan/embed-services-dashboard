namespace EmbedDashboard.Models;

public sealed class DeviceSettings
{
    public int DeviceSeconds { get; set; } = 60;
    public List<SavedDevice> Devices { get; set; } = [];
    public bool AutoAddDiscovered { get; set; } = true;
    public List<string> IgnoredHosts { get; set; } = [];
    public SoftwareSettings Software { get; set; } = new();
    public SnapshotSettings Snapshot { get; set; } = new();
    public string StationType { get; set; } = "Auto";
}

public sealed record SavedDevice(string Name, string LastKnownIP, string LastSeen);

public sealed class SoftwareSettings
{
    public string StationRoot { get; set; } = @"C:\EMBED\Installers";
    public List<SoftwarePackage> Packages { get; set; } = [];
}

public sealed class SnapshotSettings
{
    public int StationLogs { get; set; } = 5;
    public int KeepCount { get; set; } = 5;
    public int MaxAgeDays { get; set; } = 14;
}

public sealed class SoftwarePackage
{
    public string Name { get; set; } = "";
    public string Installer { get; set; } = "";
    public bool WholeFolder { get; set; } = true;
    public string Args { get; set; } = "";
    public string Copy => WholeFolder ? "Whole folder" : "Installer only";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Result { get; set; } = "";
}
