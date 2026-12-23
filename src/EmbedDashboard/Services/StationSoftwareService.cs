using System.IO;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed record SoftwareResult(string Folder, string Message);

public sealed class StationSoftwareService
{
    public static bool ValidPackageName(string name) =>
        name.Length is > 0 and <= 100 && name != "." && name != ".." &&
        name == name.Trim(' ', '.') && name.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '_' or '-' or '(' or ')');

    public static bool ValidRoot(string root) =>
        Regex.IsMatch(root, @"^[A-Za-z]:\\[^*?""<>|&%!^\r\n]+$", RegexOptions.None, TimeSpan.FromSeconds(1)) &&
        !root.Split('\\').Any(part => part is "." or "..");

    public static string UncRoot(string target, string root)
    {
        if (!DeviceMonitorService.IsValidName(target)) throw new ArgumentException("Invalid station name.");
        if (!ValidRoot(root)) throw new ArgumentException(@"Station folder must be a local path, e.g. C:\EMBED\Installers.");
        return $@"\\{target}\{root[0]}${root[2..]}";
    }

    public SoftwareResult Copy(string target, string root, SoftwarePackage package, bool install)
    {
        if (!ValidPackageName(package.Name)) throw new ArgumentException("Invalid package name.");
        if (!File.Exists(package.Installer)) throw new FileNotFoundException("Installer not found on this server.", package.Installer);
        var file = Path.GetFileName(package.Installer);
        if (file.IndexOfAny(['"', '&', '|', '<', '>', '%', '!', '^', '\r', '\n']) >= 0)
            throw new ArgumentException("Installer filename contains characters that cannot be used safely.");
        if (install && package.Args.IndexOfAny(['&', '|', '<', '>', '%', '!', '^', '(', ')', '\r', '\n']) >= 0)
            throw new ArgumentException("Install arguments cannot contain shell metacharacters or newlines.");
        var uncRoot = UncRoot(target, root);
        var jobName = DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N");
        var relative = Path.Combine(package.Name, jobName);
        var destination = Path.Combine(uncRoot, relative);
        var localDestination = Path.Combine(root, relative);
        var sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(package.Installer))!;
        if (Path.GetFullPath(destination).StartsWith(sourceDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The destination is inside the source folder.");
        if (install && (localDestination.Any(c => c > 127) || file.Any(c => c > 127) || package.Args.Any(c => c > 127)))
            throw new ArgumentException("Installer paths and arguments must contain ASCII characters for remote installation.");
        var files = package.WholeFolder ? ListFiles(sourceDirectory) : [package.Installer];
        Directory.CreateDirectory(destination);
        foreach (var source in files)
        {
            var relativePath = package.WholeFolder ? Path.GetRelativePath(sourceDirectory, source) : file;
            var outputPath = Path.Combine(destination, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            CopyFile(source, outputPath);
        }
        if (!install) return new SoftwareResult(localDestination, "Copied and verified.");

        var args = package.Args.Trim();
        var installerPath = Path.Combine(localDestination, file);
        var command = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)
            ? $"msiexec.exe /i \"{installerPath}\" {(args.Length == 0 ? "/qn /norestart" : args)} /l*v \"{Path.Combine(localDestination, "_install.log")}\""
            : $"\"{installerPath}\" {args}";
        var script = $"@echo off\r\n{command}\r\nset \"result=%errorlevel%\"\r\n>\"{Path.Combine(localDestination, "_exitcode.txt")}\" echo %result%\r\n";
        File.WriteAllText(Path.Combine(destination, "_install.cmd"), script, Encoding.ASCII);
        var scope = new ManagementScope($@"\\{target}\root\cimv2",
            new ConnectionOptions { Timeout = TimeSpan.FromSeconds(30), Impersonation = ImpersonationLevel.Impersonate });
        scope.Connect();
        using var processClass = new ManagementClass(scope, new ManagementPath("Win32_Process"), null);
        using var input = processClass.GetMethodParameters("Create");
        input["CommandLine"] = $"cmd.exe /d /c \"\"{Path.Combine(localDestination, "_install.cmd")}\"\"";
        input["CurrentDirectory"] = localDestination;
        using var output = processClass.InvokeMethod("Create", input, null);
        var code = Convert.ToUInt32(output["ReturnValue"]);
        if (code != 0) throw new InvalidOperationException($"Windows refused to start the installer (WMI return {code}).");
        var pid = Convert.ToUInt32(output["ProcessId"]);
        var exitPath = Path.Combine(destination, "_exitcode.txt");
        var deadline = DateTime.UtcNow.AddMinutes(30);
        while (!File.Exists(exitPath) && DateTime.UtcNow < deadline) Thread.Sleep(5000);
        if (!File.Exists(exitPath))
            throw new TimeoutException($"No installer exit code after 30 minutes. PID {pid} may still be running; check the station before retrying.");
        var exitText = File.ReadAllText(exitPath).Trim();
        if (!int.TryParse(exitText, out var exitCode)) throw new InvalidDataException("Could not read the installer exit code.");
        var message = exitCode switch
        {
            0 => "Installed successfully.",
            3010 => "Installed; restart the station to finish.",
            1641 => "Installed; the installer is restarting the station.",
            _ => throw new InvalidOperationException($"Installer exited with code {exitCode}; check {localDestination} on the station.")
        };
        return new SoftwareResult(localDestination, message);
    }

    private static List<string> ListFiles(string source)
    {
        var result = new List<string>();
        var pending = new Queue<string>();
        pending.Enqueue(source);
        while (pending.TryDequeue(out var directory))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Refusing to copy linked directory: {directory}");
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Refusing to copy link: {file}");
                result.Add(file);
            }
            foreach (var child in Directory.EnumerateDirectories(directory)) pending.Enqueue(child);
        }
        return result;
    }

    private static void CopyFile(string source, string destination)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"Refusing to copy link: {source}");
        File.Copy(source, destination, false);
        if (new FileInfo(source).Length != new FileInfo(destination).Length)
            throw new IOException($"Copied file size differs: {source}");
    }
}
