using EmbedDashboard.Services;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

Require(DeviceMonitorService.IsValidName("KIOSK-01") && DeviceMonitorService.IsValidName("10.0.0.10") &&
        !DeviceMonitorService.IsValidName("host /evil") && !DeviceMonitorService.IsValidName(""),
    "Invalid device name validation.");
Require(DeviceMonitorService.Status(new("pc", "", false, false, ""), "") == "Unresolved", "Unresolved status.");
Require(DeviceMonitorService.Status(new("pc", "", true, false, ""), "10.0.0.1") == "Online (no DNS)", "DNS fallback status.");
Require(DeviceMonitorService.Status(new("pc", "10.0.0.1", true, false, ""), "") == "Online (no RDP)", "Ping-only status.");
Require(DeviceMonitorService.Status(new("pc", "10.0.0.1", false, true, ""), "") == "Online", "RDP-only status.");
Require(DeviceMonitorService.Status(new("pc", "10.0.0.1", false, false, ""), "") == "Offline", "Offline status.");

var directory = Path.Combine(Path.GetTempPath(), $"embed-device-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    var legacy = Path.Combine(directory, "legacy.json");
    var current = Path.Combine(directory, "settings.json");
    File.WriteAllText(legacy, """{"DeviceSeconds":120,"Devices":[{"Name":"KIOSK1","LastKnownIP":"10.0.0.2","LastSeen":"yesterday"}],"SqlServer":"ignored"}""");
    var store = new DeviceSettingsStore(current, legacy);
    var settings = store.Load();
    Require(settings.DeviceSeconds == 120 && settings.Devices.Count == 1 && settings.Devices[0].LastKnownIP == "10.0.0.2",
        "Legacy settings import failed.");
    settings.DeviceSeconds = 90;
    store.Save(settings);
    Require(store.Load().DeviceSeconds == 90 && File.ReadAllText(legacy).Contains("120"),
        "Per-user settings should take precedence without modifying legacy configuration.");
    File.WriteAllText(current, """{"DeviceSeconds":10,"Devices":[]}""");
    try { store.Load(); throw new Exception("Invalid interval accepted."); }
    catch (InvalidDataException) { }
}
finally
{
    File.Delete(Path.Combine(directory, "settings.json"));
    File.Delete(Path.Combine(directory, "legacy.json"));
    Directory.Delete(directory);
}
Console.WriteLine("Device monitoring tests passed.");
