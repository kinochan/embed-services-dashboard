using EmbedDashboard.Services;
using EmbedDashboard.Models;
using System.IO.Compression;
using System.Net;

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

var plan = DeviceDiscoveryService.Plan([
    (IPAddress.Parse("10.0.0.1"), 16), (IPAddress.Parse("10.0.0.2"), 24),
    (IPAddress.Parse("10.0.1.1"), 24), (IPAddress.Parse("10.0.2.1"), 24),
    (IPAddress.Parse("10.0.3.1"), 24), (IPAddress.Parse("10.0.4.1"), 24)
]);
Require(plan.Addresses.Count == 1020 && plan.Truncated && !plan.Addresses.Contains("10.0.0.1") &&
        !plan.Addresses.Contains("10.0.0.2") && !plan.Addresses.Contains("10.0.0.255") &&
        plan.Addresses.Distinct().Count() == plan.Addresses.Count && plan.Networks.Count == 5,
    "Discovery network planning or 1,020-address limit failed.");

var directory = Path.Combine(Path.GetTempPath(), $"embed-device-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    var historyPath = Path.Combine(directory, "export.csv");
    HistoryStore.Export(historyPath, [
        new HistoryEntry(new DateTime(2026, 12, 4, 9, 8, 7), "Café, \"Station\"", "Devices",
            "Offline", "Online", "first line\nsecond line"),
        new HistoryEntry(new DateTime(2026, 12, 3), "=1+1", "  @formula", "\tunsafe", "-1", "+test")
    ]);
    var exported = File.ReadAllBytes(historyPath);
    Require(exported.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }), "History CSV must have a UTF-8 BOM.");
    var csv = File.ReadAllText(historyPath);
    Require(csv.StartsWith("Time,Service,Group,Was,Now,Note") &&
            csv.Contains("\"2026-12-04 09:08:07\",\"Café, \"\"Station\"\"\",\"Devices\",\"Offline\",\"Online\",\"first line\nsecond line\"") &&
            csv.Contains("\"'=1+1\",\"'  @formula\",\"'\tunsafe\",\"'-1\",\"'+test\""),
        "History CSV fields, quoting, ordering, or formula protection failed.");
    HistoryStore.Export(historyPath, []);
    Require(File.ReadAllText(historyPath) == "Time,Service,Group,Was,Now,Note" + Environment.NewLine,
        "Empty history export should contain only the header.");
    File.Delete(historyPath);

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

    var root = Path.Combine(directory, "ecs");
    var pos = Path.Combine(root, "POS", "Logs");
    var prizes = Path.Combine(root, "POS", "RedPro", "Logs");
    var shared = Path.Combine(root, "Logs");
    var output = Path.Combine(directory, "snapshots");
    Directory.CreateDirectory(pos);
    Directory.CreateDirectory(prizes);
    Directory.CreateDirectory(shared);
    var paths = new[]
    {
        Path.Combine(pos, "SALES_2026-11-29.0.log"),
        Path.Combine(prizes, "PRIZES_REDPRO1_2026-11-29.0.log"),
        Path.Combine(prizes, "RedPro - Error Log - 2026-11-29.log"),
        Path.Combine(shared, "Kiosk1 Log.log")
    };
    File.WriteAllText(paths[0], "2026-11-29 12:00:00 ERROR | Bad Request\n");
    File.WriteAllText(paths[1], "All good\n");
    File.WriteAllText(paths[2], "ECS Debug Message:\n====\nScanner failure\n");
    File.WriteAllText(paths[3], "Kiosk should not be included\n");
    var rulesPath = Path.Combine(directory, "rules.json");
    var snapshot = new StationSnapshotService().Run("REDPOS1", root, 1, rulesPath, output);
    Require(snapshot.StationType == "RedPOS" && snapshot.Findings.Any(finding => finding.Finding.Contains("Bad Request")) &&
            snapshot.Findings.Any(finding => finding.Finding.Contains("Scanner failure")), "Snapshot findings or station detection failed.");
    using (var archive = ZipFile.OpenRead(snapshot.Zip))
    {
        var names = archive.Entries.Select(entry => entry.FullName).ToArray();
        Require(names.Contains("00_Findings.txt") && names.Any(name => name.Contains("RedPro - Error Log")) &&
                !names.Any(name => name.StartsWith("Logs/Kiosk/")), "Snapshot archive contains incorrect files.");
    }
    Require(StationSnapshotService.Family("RedPro - Error Log - 2026-11-29.log") ==
            StationSnapshotService.Family("RedPro - Error Log - 2026-11-28.log"), "Log family grouping failed.");
    var old = Path.Combine(output, "Station_REDPOS1_20200101_010101.zip");
    var unrelated = Path.Combine(output, "Station_REDPOS10_20200101_010101.zip");
    var unrecognized = Path.Combine(output, "Station_manual.zip");
    File.WriteAllText(old, "");
    File.WriteAllText(unrelated, "");
    File.WriteAllText(unrecognized, "");
    File.SetLastWriteTime(old, DateTime.Now.AddDays(-20));
    var warnings = StationSnapshotService.PruneSnapshots(output, snapshot.Zip, 1, 0);
    Require(warnings.Count == 0 && !File.Exists(old) && File.Exists(snapshot.Zip) &&
            File.Exists(unrelated) && File.Exists(unrecognized), "Snapshot per-host retention failed.");
    File.Delete(unrelated);
    File.Delete(unrecognized);
    File.WriteAllText(old, "");
    File.SetLastWriteTime(old, DateTime.Now.AddDays(-20));
    warnings = StationSnapshotService.PruneSnapshots(output, snapshot.Zip, 100, 14);
    Require(warnings.Count == 0 && !File.Exists(old) && File.Exists(snapshot.Zip),
        "Snapshot age retention failed.");
    File.Delete(snapshot.Zip);
    File.Delete(rulesPath);
    foreach (var path in paths) File.Delete(path);
    Directory.Delete(pos);
    Directory.Delete(prizes);
    Directory.Delete(Path.Combine(root, "POS", "RedPro"));
    Directory.Delete(Path.Combine(root, "POS"));
    Directory.Delete(shared);
    Directory.Delete(root);
    Directory.Delete(output);
}
finally
{
    File.Delete(Path.Combine(directory, "settings.json"));
    File.Delete(Path.Combine(directory, "legacy.json"));
    Directory.Delete(directory);
}
Console.WriteLine("Device monitoring tests passed.");
