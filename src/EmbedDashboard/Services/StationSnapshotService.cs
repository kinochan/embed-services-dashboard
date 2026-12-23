using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public sealed record StationFinding(string Severity, string Source, string Finding, int Times,
    string First, string Last, string Fix, string Sample);
public sealed record StationSnapshotResult(string Host, string StationType, string Zip,
    IReadOnlyList<StationFinding> Findings, IReadOnlyList<string> Probed, IReadOnlyList<string> Files, long Lines,
    IReadOnlyList<string> Warnings);
public sealed record FindingRule(string Match, bool Regex, string Severity, string Finding, string Fix, string Source);
public sealed record FindingRules(int Version, IReadOnlyList<FindingRule> Entries);

public sealed class StationSnapshotService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
    private static readonly string DataRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ECS7", "Dashboard");
    public static string FindingsPath => Path.Combine(DataRoot, "LogFindings.json");
    public static string SnapshotsPath => Path.Combine(DataRoot, "Snapshots", "Stations");

    private sealed record Profile(string Key, string Label, string[] Folders, string[] Shared, string Preferred);
    private static readonly Profile[] Profiles =
    [
        new("Kiosk", "Kiosk", [@"Kiosk\Logs"], ["Kiosk"], "Kiosk"),
        new("POS", "POS", [@"POS\Logs"], ["SALES"], "SALES"),
        new("Prizes", "Prizes (RedPro)", [@"POS\RedPro\Logs", @"RedPro\Logs"], ["PRIZES", "RedPro"], "PRIZES")
    ];

    public StationSnapshotResult Run(string name, string target, int count, int keepCount, int maxAgeDays, string stationType = "Auto") =>
        Run(ResolveName(name), ResolveRoot(target), count, FindingsPath, SnapshotsPath, stationType, keepCount, maxAgeDays);

    internal StationSnapshotResult Run(string name, string root, int count, string rulesPath, string destination,
        string stationType = "Auto", int keepCount = 5, int maxAgeDays = 14)
    {
        if (count is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(count), "Logs to pull must be 1 to 10.");
        if (keepCount is < 1 or > 100 || maxAgeDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(keepCount), "Retention must be 1 to 100 snapshots and 0 to 365 days.");
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Could not open {root}; check station access and permissions.");
        var rules = LoadRules(rulesPath);
        var probed = new List<string>();
        var found = new Dictionary<string, List<FileInfo>>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in Profiles)
        {
            var files = new List<FileInfo>();
            foreach (var relative in profile.Folders)
            {
                var folder = Path.Combine(root, relative.Replace('\\', Path.DirectorySeparatorChar));
                try
                {
                    files.AddRange(Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly).Where(IsLog).Select(path => new FileInfo(path)));
                    foreach (var subdirectory in Directory.EnumerateDirectories(folder))
                        if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) == 0)
                            files.AddRange(Directory.EnumerateFiles(subdirectory).Where(IsLog).Select(path => new FileInfo(path)));
                }
                catch (DirectoryNotFoundException) { }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    probed.Add($"{profile.Label}: {folder} could not be read: {exception.Message}");
                }
            }
            var shared = Path.Combine(root, "Logs");
            try
            {
                files.AddRange(Directory.EnumerateFiles(shared).Where(path => IsLog(path) &&
                    profile.Shared.Any(prefix => Path.GetFileName(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                    .Select(path => new FileInfo(path)));
            }
            catch (DirectoryNotFoundException) { }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                probed.Add($"{profile.Label}: {shared} could not be read: {exception.Message}");
            }
            if (profile.Key == "Prizes" && files.Count == 0)
            {
                foreach (var path in SearchShallow(root, 3, probed))
                {
                    var file = Path.GetFileName(path);
                    if (IsLog(path) && profile.Shared.Any(prefix => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                        files.Add(new FileInfo(path));
                }
                if (files.Count > 0) probed.Add("Prizes: usual folders empty; found logs by searching under ECS7.");
            }
            files = files.DistinctBy(file => file.FullName, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(file => file.LastWriteTime).ToList();
            if (files.Count > 0)
            {
                found[profile.Key] = files;
                probed.Add($"{profile.Label}: {files.Count} file(s) in {string.Join("; ", files.Select(file => file.DirectoryName).Distinct())}");
            }
            else probed.Add($"{profile.Label}: no logs found; checked {string.Join(", ", profile.Folders)} and Logs.");
        }
        if (found.Count == 0) throw new InvalidOperationException($"No Kiosk, POS or Prizes logs found. {string.Join(" ", probed)}");
        var shortName = name.Split('.')[0];
        var type = stationType == "Auto" ? ChooseType(shortName, found) : stationType;
        if (type is not ("Kiosk" or "RedPOS" or "RedPro" or "Unknown")) throw new ArgumentException("Invalid station type.");
        var sources = type switch
        {
            "Kiosk" => new[] { "Kiosk" },
            "RedPOS" => new[] { "POS", "Prizes" },
            "RedPro" => new[] { "Prizes" },
            _ => found.Keys.ToArray()
        };
        var selected = new List<(Profile Profile, FileInfo File)>();
        foreach (var key in sources.Where(found.ContainsKey))
        {
            var profile = Profiles.First(item => item.Key == key);
            var files = found[key];
            var picked = new List<FileInfo>();
            var families = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var preferred = files.FirstOrDefault(file => file.Name.StartsWith(profile.Preferred, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null) { picked.Add(preferred); families.Add(Family(preferred.Name)); }
            foreach (var file in files)
            {
                if (picked.Count >= count) break;
                if (families.Add(Family(file.Name))) picked.Add(file);
            }
            if (key == "Prizes")
                foreach (var file in files.Where(file => file.Name.Contains("Error Log", StringComparison.OrdinalIgnoreCase)))
                    if (families.Add(Family(file.Name))) picked.Add(file);
            selected.AddRange(picked.Select(file => (profile, file)));
        }
        if (selected.Count == 0) throw new InvalidOperationException($"No logs for {type} were found. {string.Join(" ", probed)}");

        Directory.CreateDirectory(destination);
        var safeName = string.Concat(shortName.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_'));
        var zipPath = Path.Combine(destination, $"Station_{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.zip");
        var temporaryFiles = new List<string>();
        try
        {
            var copies = new List<(Profile Profile, FileInfo Original, string Copy)>();
            foreach (var (profile, file) in selected)
            {
                var temp = Path.GetTempFileName();
                temporaryFiles.Add(temp);
                using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var output = File.Create(temp);
                input.CopyTo(output);
                copies.Add((profile, file, temp));
            }
            var (findings, lines) = Analyze(copies.Select(item => (item.Profile.Key, item.Profile.Label, item.Copy, item.Original.LastWriteTime)), rules);
            var fileDescriptions = copies.Select(item => $"[{item.Profile.Label}] {item.Original.Name} ({item.Original.Length / 1024:N0} KB, written {item.Original.LastWriteTime:yyyy-MM-dd HH:mm})").ToArray();
            var report = FormatReport(shortName, type, findings, probed, fileDescriptions, lines);
            using (var zipFile = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(zipFile, ZipArchiveMode.Create))
            {
                var reportEntry = zip.CreateEntry("00_Findings.txt");
                using (var writer = new StreamWriter(reportEntry.Open(), Encoding.UTF8)) writer.Write(report);
                foreach (var copy in copies)
                {
                    var entry = zip.CreateEntry($"Logs/{copy.Profile.Key}/{copy.Original.Name}", CompressionLevel.Optimal);
                    using var input = File.OpenRead(copy.Copy);
                    using var output = entry.Open();
                    input.CopyTo(output);
                }
            }
            var warnings = PruneSnapshots(destination, zipPath, keepCount, maxAgeDays);
            return new StationSnapshotResult(shortName, type, zipPath, findings, probed, fileDescriptions, lines, warnings);
        }
            catch
            {
                if (File.Exists(zipPath)) File.Delete(zipPath);
                throw;
            }
            finally
            {
                foreach (var path in temporaryFiles) File.Delete(path);
            }
        }

        internal static IReadOnlyList<string> PruneSnapshots(string directory, string current, int keepCount, int maxAgeDays)
        {
            var warnings = new List<string>();
            try
            {
                var snapshots = Directory.EnumerateFiles(directory, "Station_*.zip")
                    .Select(path => (File: new FileInfo(path), Match: Regex.Match(Path.GetFileName(path),
                        @"^Station_(.+)_\d{8}_\d{6}(?:_[a-f0-9]{32})?\.zip$", RegexOptions.IgnoreCase, RegexTimeout)))
                    .Where(item => item.Match.Success)
                    .GroupBy(item => item.Match.Groups[1].Value, StringComparer.OrdinalIgnoreCase);
                var cutoff = DateTime.Now.AddDays(-maxAgeDays);
                foreach (var group in snapshots)
                {
                    var index = 0;
                    foreach (var item in group.OrderByDescending(item => item.File.LastWriteTimeUtc))
                    {
                        if ((index++ < keepCount && (maxAgeDays == 0 || item.File.LastWriteTime >= cutoff)) ||
                            string.Equals(item.File.FullName, Path.GetFullPath(current), StringComparison.OrdinalIgnoreCase)) continue;
                        try { item.File.Delete(); }
                        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                        { warnings.Add($"Could not remove old snapshot {item.File.Name}: {exception.Message}"); }
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { warnings.Add($"Could not apply snapshot retention: {exception.Message}"); }
            return warnings;
        }

    private static string ResolveRoot(string target)
    {
        if (!DeviceMonitorService.IsValidName(target)) throw new ArgumentException("Invalid device name.");
        if (target.Equals("localhost", StringComparison.OrdinalIgnoreCase) || target == "127.0.0.1" ||
            target.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(target, out var address) && Dns.GetHostAddresses(Dns.GetHostName()).Contains(address))
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ECS7");
        return $@"\\{target}\C$\Program Files (x86)\ECS7";
    }

    private static string ResolveName(string name)
    {
        if (!IPAddress.TryParse(name, out _)) return name;
        try { return Dns.GetHostEntryAsync(name).WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult().HostName; }
        catch (Exception exception) when (exception is System.Net.Sockets.SocketException or TimeoutException) { return name; }
    }

    private static bool IsLog(string path) => Path.GetExtension(path).Equals(".log", StringComparison.OrdinalIgnoreCase) ||
                                               Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> SearchShallow(string root, int depth, List<string> errors)
    {
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((root, 0));
        while (queue.TryDequeue(out var item))
        {
            string[] files;
            string[] directories;
            try
            {
                files = Directory.GetFiles(item.Path);
                directories = item.Depth < depth ? Directory.GetDirectories(item.Path) : [];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                errors.Add($"Could not search {item.Path}: {exception.Message}");
                continue;
            }
            foreach (var file in files) yield return file;
            foreach (var directory in directories)
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                    queue.Enqueue((directory, item.Depth + 1));
            }
        }
    }

    internal static string Family(string name)
    {
        var value = Regex.Replace(name, @"\.(log|txt)$", "", RegexOptions.IgnoreCase, RegexTimeout);
        value = Regex.Replace(value, @"\s*\d{4}-\d{2}-\d{2}\.\d+$|\s*-\s*\d{4}-\d{2}-\d{2}$|_\d{8}\.\d+$|\.\d+$", "", RegexOptions.IgnoreCase, RegexTimeout);
        return value.Trim();
    }

    private static string ChooseType(string name, Dictionary<string, List<FileInfo>> found)
    {
        var hinted = Regex.IsMatch(name, @"^(REDPOS|REDPOSITION|RPOS|POS)[-_]?\d+", RegexOptions.IgnoreCase, RegexTimeout) ? "RedPOS" :
            name.StartsWith("REDPRO", StringComparison.OrdinalIgnoreCase) ? "RedPro" :
            name.StartsWith("KIOSK", StringComparison.OrdinalIgnoreCase) ? "Kiosk" : "";
        if (hinted == "RedPOS" && (found.ContainsKey("POS") || found.ContainsKey("Prizes")) ||
            hinted == "RedPro" && found.ContainsKey("Prizes") || hinted == "Kiosk" && found.ContainsKey("Kiosk")) return hinted;
        var candidates = new[] { ("Kiosk", new[] { "Kiosk" }), ("RedPOS", new[] { "POS", "Prizes" }), ("RedPro", new[] { "Prizes" }) };
        return candidates.Where(candidate => candidate.Item2.All(found.ContainsKey))
            .OrderByDescending(candidate => candidate.Item2.Count(key => (DateTime.Now - found[key][0].LastWriteTime).TotalHours <= 24) * 10 + candidate.Item2.Length)
            .Select(candidate => candidate.Item1).FirstOrDefault() ?? "Unknown";
    }

    private static IReadOnlyList<FindingRule> LoadRules(string path)
    {
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(new FindingRules(4, DefaultRules()), JsonOptions));
        }
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var entries = root.ValueKind == JsonValueKind.Array ? root :
            root.TryGetProperty("Entries", out var value) ? value : throw new InvalidDataException("Finding rules do not contain Entries.");
        var rules = JsonSerializer.Deserialize<List<FindingRule>>(entries.GetRawText(), JsonOptions)
            ?? throw new InvalidDataException("Finding rules are empty.");
        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Match) || string.IsNullOrWhiteSpace(rule.Finding) ||
                rule.Severity is not ("Error" or "Warning" or "Info"))
                throw new InvalidDataException("The findings file contains an invalid rule.");
            if (rule.Regex) _ = new Regex(rule.Match, RegexOptions.IgnoreCase, RegexTimeout);
        }
        return rules;
    }

    private static IReadOnlyList<FindingRule> DefaultRules() =>
    [
        new("STR-Ethernet error|STR disconnected|SmartTouchReader failed to initialise|error creating a socket for comms", true, "Error", "STR reader error / disconnected", "1) Verify the Ethernet USB connection\n2) Check NCPA.cpl: IP 172.16.254.2, subnet 255.255.255.252.", "Kiosk"),
        new("Note Validator Not Responding|Vald Sensor Fault", true, "Error", "Note acceptor not connecting", "1) Verify acceptor type (GBA or MEI)\n2) GBA: check USB dongle, serial module and Astrosys/CCtalk in GURU\n3) MEI: check IO board connection\n4) Verify COM ports and hardware IDs in Device Manager.", "Kiosk"),
        new("Unable to dispense cards|Card Dispenser is currently not working|ERROR RETRIEVING AVAILABLE CARDS", true, "Warning", "Card dispenser error", "1) Check and refill the card hopper\n2) Check for jams and reload\n3) Verify power and connection\n4) If errors continue, hardware may be failing.", "Kiosk"),
        new("configure at least one form of payment acceptance", false, "Error", "No payment method configured", "1) Verify EPG / PIN pad setup\n2) Check note and coin acceptors\n3) Check drivers and COM ports in Device Manager match GURU.", "Kiosk"),
        new("invalid station number", false, "Error", "Invalid station number", "Verify the station number matches GURU / the till setup.", "Kiosk"),
        new("unknown barcode|Error Opening Serial Port", true, "Error", "Scanner error (any scanner model/color)", "1) Check scanner cable / cradle\n2) Verify COM port in Device Manager matches GURU\n3) If still failing, reset scanner/cradle and reload the Embed config.", "Prizes"),
        new("Unable to Exit Application|Exit Application Unavailable", true, "Error", "Unable to exit application", "1) Finish or cancel open/parked transactions\n2) Verify permission to exit.", "Prizes"),
        new("Bad Request", false, "Error", "Bad Request on SALES launch", "1) Check Chrome Local Network Access (Chrome 142+)\n2) Disable the Local Network Access flag and relaunch.", "POS"),
        new("ClientNotConnectedToServer|Unable to open a connection|UnableToOpenConnection|Pipeline is closed", true, "Error", "PIN pad not connected", "1) Check PIN pad power and cable\n2) Verify PIN pad config in EPG\n3) Restart EPG.", "")
    ];

    private static (IReadOnlyList<StationFinding> Findings, long Lines) Analyze(
        IEnumerable<(string Key, string Label, string Path, DateTime Written)> files, IReadOnlyList<FindingRule> rules)
    {
        var compiled = rules.Select(rule => rule.Regex ? new Regex(rule.Match, RegexOptions.IgnoreCase, RegexTimeout) : null).ToArray();
        var hits = new Dictionary<string, StationFinding>(StringComparer.OrdinalIgnoreCase);
        var messages = new Dictionary<string, (int Count, string First, string Last, string Source)>(StringComparer.Ordinal);
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        long count = 0;
        foreach (var file in files)
        {
            var debug = false;
            foreach (var line in File.ReadLines(file.Path))
            {
                if (line.Length == 0) continue;
                count++;
                if (line.Trim() == "ECS Debug Message:") { debug = true; continue; }
                if (debug && Regex.IsMatch(line, @"^=+\s*$", RegexOptions.None, RegexTimeout)) continue;
                var bar = line.IndexOf(" | ", StringComparison.Ordinal);
                var head = bar is > 0 and < 48 ? line[..bar] : "";
                var timestamp = head.Length >= 19 ? head[..19] : "";
                var level = head.Split(' ').LastOrDefault()?.ToUpperInvariant() ?? "";
                var message = head.Length > 0 ? line[(bar + 3)..] : line;
                if (message.StartsWith("Application version ", StringComparison.Ordinal))
                    versions[file.Label] = message["Application version ".Length..].Trim();
                if (messages.TryGetValue(message, out var previous))
                    messages[message] = previous with { Count = previous.Count + 1, Last = timestamp };
                else if (messages.Count < 20_000)
                    messages[message] = (1, timestamp, timestamp, file.Label);
                var ruleIndex = -1;
                for (var i = 0; i < rules.Count; i++)
                {
                    var rule = rules[i];
                    if (!string.IsNullOrEmpty(rule.Source) && !rule.Source.Equals(file.Key, StringComparison.OrdinalIgnoreCase)) continue;
                    if (compiled[i]?.IsMatch(line) ?? line.Contains(rule.Match, StringComparison.OrdinalIgnoreCase)) { ruleIndex = i; break; }
                }
                string key, severity, title, fix;
                if (ruleIndex >= 0)
                {
                    var rule = rules[ruleIndex];
                    key = "rule:" + ruleIndex;
                    severity = rule.Severity; title = rule.Finding; fix = rule.Fix ?? "";
                }
                else if (debug || level is "ERROR" or "FATAL" or "WARN" or "WARNING" ||
                         line.Contains("Exception", StringComparison.OrdinalIgnoreCase))
                {
                    key = file.Key + "|" + Regex.Replace(message, @"\d+", "#", RegexOptions.None, RegexTimeout);
                    if (key.Length > 200) key = key[..200];
                    severity = level is "WARN" or "WARNING" ? "Warning" : "Error";
                    title = "Log error: " + (message.Length > 120 ? message[..120] + "..." : message);
                    fix = "Not in the findings list yet; check the log line.";
                }
                else { debug = false; continue; }
                debug = false;
                if (hits.TryGetValue(key, out var old)) hits[key] = old with { Times = old.Times + 1, Last = timestamp };
                else if (hits.Count < 500) hits[key] = new StationFinding(severity, file.Label, title, 1, timestamp, timestamp, fix, line);
            }
        }
        foreach (var group in files.GroupBy(file => file.Label))
        {
            var newest = group.MaxBy(file => file.Written);
            if ((DateTime.Now - newest.Written).TotalHours >= 2)
                hits["stale:" + group.Key] = new StationFinding("Warning", group.Key,
                    $"Newest log was last written {newest.Written:yyyy-MM-dd HH:mm}", 1, "", "", "Check the application is running.", "");
        }
        if (count >= 2000 && messages.Count > 0)
        {
            var top = messages.MaxBy(pair => pair.Value.Count);
            if (top.Value.Count >= 2000 && (double)top.Value.Count / count >= 0.5)
            {
                var sample = top.Key.Length > 80 ? top.Key[..80] + "..." : top.Key;
                hits["flood"] = new StationFinding("Warning", top.Value.Source,
                    $"Log flooding: the same line repeats ({top.Value.Count:N0} times): \"{sample}\"",
                    top.Value.Count, top.Value.First, top.Value.Last,
                    "Check the application stays open, restart it, and escalate with the snapshot if it continues.", top.Key);
            }
        }
        foreach (var (label, version) in versions)
            hits["version:" + label] = new StationFinding("Info", label, $"{label} app version {version}", 1, "", "", "", "");
        var result = hits.Values.OrderByDescending(hit => hit.Severity == "Error" ? 2 : hit.Severity == "Warning" ? 1 : 0)
            .ThenByDescending(hit => hit.Times).ToList();
        if (!result.Any(hit => hit.Severity is "Error" or "Warning"))
            result.Insert(0, new StationFinding("OK", "", "No known errors found in the pulled logs", 0, "", "", "", ""));
        return (result, count);
    }

    public static string FormatReport(string host, string type, IReadOnlyList<StationFinding> findings,
        IReadOnlyList<string> probed, IReadOnlyList<string> files, long lines)
    {
        var text = new StringBuilder($"Station snapshot - {host} ({type})\nLines read: {lines}\n\n");
        foreach (var note in probed) text.AppendLine(note);
        foreach (var finding in findings)
        {
            var repeat = RepeatNote(finding);
            text.AppendLine($"\n[{finding.Source}] [{finding.Severity}] {finding.Finding} (x{finding.Times}, last {finding.Last})");
            if (repeat.Length > 0) text.AppendLine($"Repeat rate: {repeat}");
            if (!string.IsNullOrEmpty(finding.Fix)) text.AppendLine($"What to try: {finding.Fix}");
            if (!string.IsNullOrEmpty(finding.Sample)) text.AppendLine($"Log line: {finding.Sample}");
        }
        text.AppendLine("\nFiles copied:");
        foreach (var file in files) text.AppendLine(file);
        return text.ToString();
    }

    public static string RepeatNote(StationFinding finding)
    {
        if (finding.Times < 3 ||
            !DateTime.TryParseExact(finding.First, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            !DateTime.TryParseExact(finding.Last, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
            return "";
        var seconds = (last - first).TotalSeconds / (finding.Times - 1);
        if (seconds <= 0) return "";
        return seconds >= 3600 ? $"about every {seconds / 3600:N1} hours" :
            seconds >= 60 ? $"about every {seconds / 60:N0} min" : $"about every {seconds:N0}s";
    }
}
