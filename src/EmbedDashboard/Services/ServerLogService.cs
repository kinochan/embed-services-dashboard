using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace EmbedDashboard.Services;

public sealed record ServerLogFile(string Name, string FullPath, string RelativePath, DateTime LastWriteTime, string Group);
public sealed record ServerLogScan(IReadOnlyList<ServerLogFile> Files, int MatchedCount, IReadOnlyList<string> Warnings);
public sealed record ServerLogLine(string Text, DateTime? Timestamp, string Severity);
public sealed record ServerLogTail(IReadOnlyList<ServerLogLine> Lines, bool Truncated);

public sealed class ServerLogService
{
    public static string LogRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ECS7", "Logs");

    public static readonly string[] Groups =
    [
        "ECSGenService", "EMBED API", "ECS Reports", "GURU Server", "KIOSK Service",
        "KIOSK", "SALES", "POS", "PRIZES", "EPG", "Other"
    ];

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
    private static readonly Regex Extensions = new(@"\.(log|txt|err|out|trace|csv)(\.\d+)*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly (string Group, Regex Pattern)[] Patterns =
    [
        ("ECSGenService", Pattern("ecsgen")),
        ("EMBED API", Pattern("embed.?api")),
        ("ECS Reports", Pattern("ecs.?reports|reports.?service")),
        ("GURU Server", Pattern(@"guru[\s._-]*server")),
        ("KIOSK Service", Pattern("kiosk.{0,20}service|service.{0,20}kiosk")),
        ("KIOSK", Pattern("kiosk")),
        ("SALES", Pattern("sales")),
        ("POS", Pattern(@"(^|[\\/._ -])pos([\\/._ -]|$)|point.?of.?sale")),
        ("PRIZES", Pattern("priz")),
        ("EPG", Pattern("epg"))
    ];
    private static readonly Regex Timestamp = new(
        @"(?<!\d)(?:\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:[.,]\d+)?(?:Z|[+-]\d{2}:?\d{2})?|\d{1,2}/\d{1,2}/\d{4}[ T]\d{1,2}:\d{2}:\d{2}(?:[.,]\d+)?)(?!\d)",
        RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex Error = Pattern(@"\b(error|err|fatal|critical|exception|fail(?:ed|ure)?)\b");
    private static readonly Regex Warning = Pattern(@"\b(warn(?:ing)?|wrn)\b");

    private static Regex Pattern(string value) => new(value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);

    public ServerLogScan Scan(string root, DateTime now)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Log folder not found or inaccessible: {root}");
        var files = new PriorityQueue<ServerLogFile, long>();
        var warnings = new List<string>();
        var pending = new Stack<string>();
        var count = 0;
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            try
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(directory))
                {
                    try
                    {
                        var attributes = File.GetAttributes(path);
                        if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if ((attributes & FileAttributes.Directory) != 0) { pending.Push(path); continue; }
                        var info = new FileInfo(path);
                        if (!Extensions.IsMatch(info.Name) || info.LastWriteTime < now.AddDays(-5)) continue;
                        var relative = Path.GetRelativePath(root, path);
                        var item = new ServerLogFile(info.Name, path, relative, info.LastWriteTime, Classify(info.Name, relative));
                        files.Enqueue(item, item.LastWriteTime.Ticks);
                        count++;
                        if (files.Count > 1000) files.Dequeue();
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    { warnings.Add($"{path}: {exception.Message}"); }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { warnings.Add($"{directory}: {exception.Message}"); }
        }
        return new ServerLogScan(files.UnorderedItems.Select(item => item.Element)
            .OrderByDescending(item => item.LastWriteTime).ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray(),
            count, warnings);
    }

    internal static string Classify(string name, string relativePath)
    {
        foreach (var (group, pattern) in Patterns)
        {
            if (group == "POS" && name.StartsWith("pos", StringComparison.OrdinalIgnoreCase)) return group;
            if (pattern.IsMatch(relativePath)) return group;
        }
        return "Other";
    }

    public ServerLogTail Read(string path)
    {
        var lines = new Queue<string>();
        var truncated = false;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        while (reader.ReadLine() is { } line)
        {
            if (lines.Count == 5000) { lines.Dequeue(); truncated = true; }
            lines.Enqueue(line);
        }
        return new ServerLogTail(lines.Select(Parse).ToArray(), truncated);
    }

    internal static ServerLogLine Parse(string line)
    {
        var match = Timestamp.Match(line);
        DateTime? timestamp = match.Success && DateTime.TryParse(match.Value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal, out var parsed) ? parsed : null;
        var severity = Error.IsMatch(line) ? "Error" : Warning.IsMatch(line) ? "Warning" : "Other";
        return new ServerLogLine(line, timestamp, severity);
    }

    internal static IReadOnlyList<ServerLogLine> Filter(IReadOnlyList<ServerLogLine> lines,
        string severity, string time, DateTime now) =>
        lines.Where(line =>
            (severity == "All" || severity == line.Severity ||
             severity == "ErrorWarning" && line.Severity is "Error" or "Warning") &&
            (time == "All" || line.Timestamp is { } date && time switch
            {
                "Hour" => date >= now.AddHours(-1),
                "Day" => date >= now.AddHours(-24),
                "Today" => date.Date == now.Date,
                _ => false
            })).ToArray();
}
