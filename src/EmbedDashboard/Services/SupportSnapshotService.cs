using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using EmbedDashboard.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;

namespace EmbedDashboard.Services;

public sealed record SupportServiceRow(string DisplayName, string Name, string Group, string Status, string Monitoring, string Error);
public sealed record SupportDeviceRow(string Name, string Status, string CurrentIp, string LastKnownIp, string LastSeen, string Detail);
public sealed record SupportSnapshotData(string Version, string SqlServer, string DatabaseVersion,
    IReadOnlyList<SupportServiceRow> Services, IReadOnlyList<HistoryEntry> History,
    IReadOnlyList<SupportDeviceRow> Devices);
public sealed record SupportSnapshotResult(string Path, IReadOnlyList<string> Warnings);

public sealed class SupportSnapshotService
{
    private static readonly string EcsRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "ECS7");
    public static string SnapshotsPath => Path.Combine(EcsRoot, "Dashboard", "Snapshots");
    private static readonly Regex SnapshotName = new(
        @"^Snapshot_.+_\d{8}_\d{6}(?:_[a-f0-9]{32})?\.zip$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public SupportSnapshotResult Create(SupportSnapshotData data, int keepCount, int maxAgeDays) =>
        Create(data, keepCount, maxAgeDays, EcsRoot, SnapshotsPath);

    internal SupportSnapshotResult Create(SupportSnapshotData data, int keepCount, int maxAgeDays,
        string ecsRoot, string snapshotsPath, IReadOnlyDictionary<string, Func<string>>? collectors = null)
    {
        ValidateRetention(keepCount, maxAgeDays);
        var sections = new Dictionary<string, string>
        {
            ["00_README.txt"] = $"EMBED Dashboard support snapshot{Environment.NewLine}" +
                $"Dashboard version: {data.Version}{Environment.NewLine}Server: {Environment.MachineName}{Environment.NewLine}" +
                $"Created: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}{Environment.NewLine}" +
                $"Created by: {Environment.UserDomainName}\\{Environment.UserName}{Environment.NewLine}" +
                $"Database version: {data.DatabaseVersion}{Environment.NewLine}",
            ["01_Services.csv"] = Csv(
                ["Service", "Name", "Group", "Status", "Monitoring", "Error"],
                data.Services.Select(row => new[] { row.DisplayName, row.Name, row.Group, row.Status, row.Monitoring, row.Error })),
            ["09_History.csv"] = Csv(
                ["Time", "ServiceName", "Group", "OldStatus", "NewStatus", "Note"],
                data.History.Select(row => new[] { row.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    row.ServiceName, row.Group, row.OldStatus, row.NewStatus, row.Note })),
            ["10_Devices.csv"] = Csv(
                ["Name", "Status", "CurrentIP", "LastKnownIP", "LastSeen", "Detail"],
                data.Devices.Select(row => new[] { row.Name, row.Status, row.CurrentIp, row.LastKnownIp, row.LastSeen, row.Detail }))
        };
        var warnings = new List<string>();
        collectors ??= new Dictionary<string, Func<string>>
        {
            ["02_Service_Details.txt"] = CollectServices,
            ["03_System.txt"] = () => CollectSystem(warnings),
            ["04_Event_Errors_24h.txt"] = () => CollectEvents(1, false),
            ["05_EMBED_SQL_Events_7d.txt"] = () => CollectEvents(7, true),
            ["06_SQL.txt"] = () => CollectSql(data.SqlServer),
            ["07_Listening_Ports.txt"] = CollectListeningPorts,
            ["08_EMBED_Versions.txt"] = () => CollectVersions(ecsRoot)
        };
        foreach (var (name, collect) in collectors)
            Capture(sections, warnings, name, collect);
        CollectLogs(ecsRoot, Path.Combine(ecsRoot, "Dashboard"), sections, warnings);
        return WriteArchive(snapshotsPath, sections, warnings, keepCount, maxAgeDays);
    }

    internal static SupportSnapshotResult WriteArchive(string directory, IReadOnlyDictionary<string, string> sections,
        IReadOnlyList<string> collectionWarnings, int keepCount, int maxAgeDays)
    {
        ValidateRetention(keepCount, maxAgeDays);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"Snapshot_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.zip");
        var created = false;
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
            foreach (var (name, content) in sections)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            if (collectionWarnings.Count > 0)
            {
                using var writer = new StreamWriter(archive.CreateEntry("Warnings.txt").Open(), new UTF8Encoding(false));
                writer.Write(string.Join(Environment.NewLine, collectionWarnings));
            }
        }
        catch (Exception exception)
        {
            try { if (created) File.Delete(path); }
            catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
            {
                throw new AggregateException("Snapshot creation failed and the incomplete ZIP could not be removed.",
                    exception, cleanupException);
            }
            throw;
        }

        var warnings = collectionWarnings.ToList();
        try
        {
            var files = Directory.EnumerateFiles(directory, "Snapshot_*.zip")
                .Select(file => new FileInfo(file))
                .Where(file => SnapshotName.IsMatch(file.Name) && (file.Attributes & FileAttributes.ReparsePoint) == 0)
                .OrderByDescending(file => string.Equals(file.FullName, path, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(file => file.LastWriteTimeUtc).ToArray();
            var cutoff = DateTime.Now.AddDays(-maxAgeDays);
            for (var index = 0; index < files.Length; index++)
            {
                var file = files[index];
                if (string.Equals(file.FullName, path, StringComparison.OrdinalIgnoreCase) ||
                    (index < keepCount && (maxAgeDays == 0 || file.LastWriteTime >= cutoff)))
                    continue;
                try { file.Delete(); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                { warnings.Add($"Could not remove old snapshot {file.Name}: {exception.Message}"); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { warnings.Add($"Could not apply snapshot retention: {exception.Message}"); }
        return new SupportSnapshotResult(path, warnings);
    }

    private static void ValidateRetention(int keepCount, int maxAgeDays)
    {
        if (keepCount is < 1 or > 100 || maxAgeDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(keepCount), "Retention must be 1 to 100 snapshots and 0 to 365 days.");
    }

    private static void Capture(Dictionary<string, string> sections, List<string> warnings, string name, Func<string> collect)
    {
        try { sections[name] = collect(); }
        catch (Exception exception)
        {
            var message = $"{name}: {exception.Message}";
            warnings.Add(message);
            sections[name] = $"Could not collect this section: {exception.Message}{Environment.NewLine}";
        }
    }

    private static string Csv(IEnumerable<string> headers, IEnumerable<string[]> rows)
    {
        static string Line(IEnumerable<string> fields) => string.Join(",", fields.Select(
            field => $"\"{field.Replace("\"", "\"\"")}\""));
        return string.Join(Environment.NewLine, new[] { Line(headers) }.Concat(rows.Select(Line))) + Environment.NewLine;
    }

    private static string CollectServices()
    {
        var names = ServiceCatalog.All.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var searcher = new ManagementObjectSearcher(
            "SELECT Name,DisplayName,State,StartMode,StartName,ExitCode,ProcessId,PathName FROM Win32_Service");
        using var objects = searcher.Get();
        var text = new StringBuilder();
        foreach (ManagementObject item in objects)
        {
            using (item)
            {
                if (item["Name"] is not string name || !names.Contains(name)) continue;
                foreach (var property in new[] { "Name", "DisplayName", "State", "StartMode", "StartName", "ExitCode", "ProcessId", "PathName" })
                    text.AppendLine($"{property}: {item[property]}");
                text.AppendLine();
            }
        }
        return text.Length == 0 ? "No catalog services installed." : text.ToString();
    }

    private static string CollectSystem(List<string> warnings)
    {
        var text = new StringBuilder($"Computer: {Environment.MachineName}{Environment.NewLine}Local time: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}{Environment.NewLine}");
        AppendWmi(text, "SELECT Caption,BuildNumber,LastBootUpTime,FreePhysicalMemory,TotalVisibleMemorySize FROM Win32_OperatingSystem");
        AppendWmi(text, "SELECT Domain FROM Win32_ComputerSystem");
        AppendWmi(text, "SELECT Name,LoadPercentage FROM Win32_Processor");
        AppendWmi(text, "SELECT DeviceID,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3");
        using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
        using var update = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        text.AppendLine($"Pending reboot: {cbs is not null || update is not null}");
        try { text.AppendLine($"Time source: {RunCommand(Path.Combine(Environment.SystemDirectory, "w32tm.exe"), "/query /source").Trim()}"); }
        catch (Exception exception)
        {
            text.AppendLine($"Time source unavailable: {exception.Message}");
            warnings.Add($"Time source unavailable: {exception.Message}");
        }
        return text.ToString();
    }

    private static void AppendWmi(StringBuilder text, string query)
    {
        using var searcher = new ManagementObjectSearcher(query);
        using var objects = searcher.Get();
        foreach (ManagementObject item in objects)
        {
            using (item)
            {
                foreach (PropertyData property in item.Properties)
                    text.AppendLine($"{property.Name}: {property.Value}");
                text.AppendLine();
            }
        }
    }

    private static string CollectEvents(int days, bool relatedOnly)
    {
        var names = ServiceCatalog.All.Select(item => item.Name).Concat(["EMBED", "ECS", "MSSQL"]).ToArray();
        var events = new List<(DateTime Time, string Text)>();
        foreach (var log in new[] { "Application", "System" })
        {
            var levels = relatedOnly ? "Level=1 or Level=2 or Level=3" : "Level=1 or Level=2";
            var query = new EventLogQuery(log, PathType.LogName,
                $"*[System[({levels}) and TimeCreated[timediff(@SystemTime) <= {days * 86400000L}]]]")
                { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            for (var count = 0; count < (relatedOnly ? 5000 : 300); count++)
            {
                using var entry = reader.ReadEvent();
                if (entry is null) break;
                var message = entry.FormatDescription() ?? "";
                if (relatedOnly && !names.Any(name =>
                        (entry.ProviderName ?? "").Contains(name, StringComparison.OrdinalIgnoreCase) ||
                        (entry.ProviderName == "Service Control Manager" && message.Contains(name, StringComparison.OrdinalIgnoreCase))))
                    continue;
                var time = entry.TimeCreated ?? DateTime.MinValue;
                events.Add((time, $"{time:yyyy-MM-dd HH:mm:ss} | {log} | {entry.ProviderName} | {entry.Id} | {string.Join(" ", message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}"));
            }
        }
        var selected = events.OrderByDescending(item => item.Time).Take(relatedOnly ? 5000 : 300).Select(item => item.Text).ToArray();
        return selected.Length == 0 ? "No matching events found." : string.Join(Environment.NewLine, selected);
    }

    private static string CollectSql(string server)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server, InitialCatalog = "master", IntegratedSecurity = true,
            TrustServerCertificate = true, ConnectTimeout = 5, ApplicationName = "EMBED Dashboard"
        };
        using var connection = new SqlConnection(builder.ConnectionString);
        connection.Open();
        var text = new StringBuilder($"SQL Server: {server}{Environment.NewLine}");
        var queries = new (string Title, string Sql)[]
        {
            ("Version", "SELECT @@SERVERNAME AS ServerName, SERVERPROPERTY('Edition') AS Edition, SERVERPROPERTY('ProductVersion') AS Version, SERVERPROPERTY('ProductLevel') AS Level"),
            ("Database file sizes (MB)", "SELECT DB_NAME(database_id) AS DbName, type_desc AS FileType, CAST(SUM(CAST(size AS bigint)) * 8 / 1024.0 AS decimal(12,1)) AS SizeMB FROM sys.master_files GROUP BY database_id, type_desc ORDER BY DbName, FileType"),
            ("Last full backup", "SELECT d.name AS DbName, d.recovery_model_desc AS Recovery, MAX(b.backup_finish_date) AS LastFullBackup FROM sys.databases d LEFT JOIN msdb.dbo.backupset b ON b.database_name = d.name AND b.type = 'D' GROUP BY d.name, d.recovery_model_desc ORDER BY d.name"),
            ("Blocked sessions", "SELECT r.session_id, r.blocking_session_id, r.wait_type, r.wait_time AS WaitMs, DB_NAME(r.database_id) AS DbName, r.command FROM sys.dm_exec_requests r WHERE r.blocking_session_id <> 0")
        };
        foreach (var (title, sql) in queries)
        {
            text.AppendLine().AppendLine($"=== {title} ===");
            using var command = connection.CreateCommand();
            command.CommandTimeout = 20;
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var any = false;
            while (reader.Read())
            {
                any = true;
                for (var index = 0; index < reader.FieldCount; index++)
                    text.Append($"{reader.GetName(index)}: {(reader.IsDBNull(index) ? "N/A" : reader.GetValue(index))}  ");
                text.AppendLine();
            }
            if (!any) text.AppendLine("None");
        }
        return text.ToString();
    }

    private static string RunCommand(string executable, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        }) ?? throw new InvalidOperationException($"Could not start {executable}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(15000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{executable} did not finish in 15 seconds.");
        }
        if (process.ExitCode != 0) throw new InvalidOperationException($"{executable} failed: {error.GetAwaiter().GetResult()}");
        return output.GetAwaiter().GetResult();
    }

    private static string CollectListeningPorts()
    {
        var lines = RunCommand(Path.Combine(Environment.SystemDirectory, "netstat.exe"), "-ano -p tcp")
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(line => line.Contains("LISTENING", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (lines.Length == 0)
            throw new InvalidOperationException("No listening TCP ports were found in netstat output.");
        var text = new StringBuilder("Protocol  Local Address  Foreign Address  State  PID  Process").AppendLine();
        foreach (var line in lines)
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var processName = "unavailable";
            if (fields.Length >= 5 && int.TryParse(fields[4], out var pid))
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    processName = process.ProcessName;
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or Win32Exception)
                { processName = $"unavailable ({exception.Message})"; }
            }
            text.AppendLine($"{line.Trim()}  {processName}");
        }
        return text.ToString();
    }

    private static string CollectVersions(string ecsRoot)
    {
        var text = new StringBuilder($"Folder: {ecsRoot}{Environment.NewLine}");
        foreach (var path in Directory.EnumerateFiles(ecsRoot).Where(path =>
                     Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                     Path.GetExtension(path).Equals(".dll", StringComparison.OrdinalIgnoreCase))
                 .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
            text.AppendLine($"{Path.GetFileName(path)} | {FileVersionInfo.GetVersionInfo(path).FileVersion} | {File.GetLastWriteTime(path):yyyy-MM-dd HH:mm:ss}");
        return text.ToString();
    }

    internal static void CollectLogs(string root, string excludedDirectory, Dictionary<string, string> sections, List<string> warnings)
    {
        if (!Directory.Exists(root))
        {
            warnings.Add($"Log folder not found or inaccessible: {root}");
            sections["Logs/none.txt"] = "EMBED folder was not found or is inaccessible.";
            return;
        }
        var pending = new Stack<string>();
        var files = new PriorityQueue<FileInfo, long>();
        var cutoff = DateTime.Now.AddHours(-48);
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
                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(excludedDirectory), StringComparison.OrdinalIgnoreCase))
                                pending.Push(path);
                            continue;
                        }
                        var info = new FileInfo(path);
                        if ((info.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase) ||
                             info.Extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)) && info.LastWriteTime > cutoff)
                        {
                            files.Enqueue(info, info.LastWriteTimeUtc.Ticks);
                            if (files.Count > 8) files.Dequeue();
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    { warnings.Add($"Could not inspect {path}: {exception.Message}"); }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { warnings.Add($"Could not scan {directory}: {exception.Message}"); }
        }
        var recent = files.UnorderedItems.Select(item => item.Element)
            .OrderByDescending(file => file.LastWriteTimeUtc).ToArray();
        if (recent.Length == 0) sections["Logs/none.txt"] = "No .log or .txt files changed in the last 48 hours.";
        for (var index = 0; index < recent.Length; index++)
        {
            var file = recent[index];
            var name = $"Logs/{index + 1:D2}_{file.Name}";
            Capture(sections, warnings, name, () =>
            {
                var lines = new Queue<string>();
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                while (reader.ReadLine() is { } line)
                {
                    if (lines.Count == 3000) lines.Dequeue();
                    lines.Enqueue(line);
                }
                return $"Source: {file.FullName}{Environment.NewLine}{string.Join(Environment.NewLine, lines)}";
            });
        }
    }
}
