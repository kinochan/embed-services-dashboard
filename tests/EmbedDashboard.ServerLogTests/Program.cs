using EmbedDashboard.Services;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var now = new DateTime(2026, 11, 29, 12, 0, 0);
var directory = Path.Combine(Path.GetTempPath(), $"embed-server-log-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
try
{
    var service = new ServerLogService();
    var cases = new (string Path, string Group)[]
    {
        ("ECSGenService/current.log", "ECSGenService"),
        ("embed-api/output.txt.1", "EMBED API"),
        ("reports-service/data.err", "ECS Reports"),
        ("guru_server/a.trace", "GURU Server"),
        ("Kiosk/service.log", "KIOSK Service"),
        ("Kiosk/client.log", "KIOSK"),
        ("sales/events.csv", "SALES"),
        ("pos/app.out", "POS"),
        ("misc/position.log", "POS"),
        ("misc/exposition.log", "Other"),
        ("prizes/a.log", "PRIZES"),
        ("epg/a.log", "EPG")
    };
    foreach (var (path, _) in cases)
    {
        var full = Path.Combine(directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "test");
        File.SetLastWriteTime(full, now.AddMinutes(-1));
    }
    var old = Path.Combine(directory, "old.log");
    File.WriteAllText(old, "old");
    File.SetLastWriteTime(old, now.AddDays(-6));
    File.WriteAllText(Path.Combine(directory, "ignored.json"), "not a log");
    var scan = service.Scan(directory, now);
    Require(scan.Files.Count == cases.Length && scan.MatchedCount == cases.Length && scan.Warnings.Count == 0,
        "Recent log scan returned incorrect files.");
    foreach (var (path, group) in cases)
        Require(scan.Files.Any(file => file.RelativePath == path.Replace('/', Path.DirectorySeparatorChar) && file.Group == group),
            $"Incorrect category for {path}.");

    var extra = Path.Combine(directory, "bulk");
    Directory.CreateDirectory(extra);
    for (var index = 0; index < 1001; index++)
    {
        var path = Path.Combine(extra, $"{index:D4}.log");
        File.WriteAllText(path, "");
        File.SetLastWriteTime(path, now.AddSeconds(-index));
    }
    scan = service.Scan(directory, now);
    Require(scan.MatchedCount == cases.Length + 1001 && scan.Files.Count == 1000 &&
            !scan.Files.Any(file => file.Name == "1000.log"), "The 1,000 newest files must be kept.");

    var log = Path.Combine(directory, "tail.log");
    File.WriteAllLines(log, Enumerable.Range(0, 5002).Select(index => $"line {index}"));
    using (var shared = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
    {
        var tail = service.Read(log);
        Require(tail.Truncated && tail.Lines.Count == 5000 && tail.Lines[0].Text == "line 2" &&
                tail.Lines[^1].Text == "line 5001", "Log tail or shared-file reading failed.");
    }
    var entries = new[]
    {
        ServerLogService.Parse("2026-11-29 11:30:00 ERROR failure"),
        ServerLogService.Parse("2026-11-29 10:00:00 WARN watch"),
        ServerLogService.Parse("11/28/2026 23:00:00 exception"),
        ServerLogService.Parse("warning without timestamp"),
        ServerLogService.Parse("2026-11-29 11:55:00 info okay")
    };
    Require(entries[0].Severity == "Error" && entries[1].Severity == "Warning" &&
            entries[2].Timestamp?.Date == now.AddDays(-1).Date, "Severity or timestamp parsing failed.");
    Require(ServerLogService.Filter(entries, "ErrorWarning", "Hour", now).Select(line => line.Text)
            .SequenceEqual([entries[0].Text]), "Combined severity and hour filter failed.");
    Require(ServerLogService.Filter(entries, "Warning", "All", now).Count == 2 &&
            ServerLogService.Filter(entries, "All", "Today", now).Count == 3 &&
            ServerLogService.Filter(entries, "All", "Day", now).Count == 4,
        "Time or severity filter failed.");
}
finally { Directory.Delete(directory, recursive: true); }
Console.WriteLine("Server log tests passed.");
