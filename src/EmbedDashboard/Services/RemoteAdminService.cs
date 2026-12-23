using System.Management;
using System.Security;

namespace EmbedDashboard.Services;

public sealed class RemoteAdminService
{
    private const uint Hklm = 0x80000002;
    private const string TerminalServer = @"System\CurrentControlSet\Control\Terminal Server";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static ManagementScope Connect(string target, string ns, string username, SecureString password)
    {
        if (!DeviceMonitorService.IsValidName(target)) throw new ArgumentException("Invalid target name.");
        var scope = new ManagementScope($@"\\{target}\{ns}", new ConnectionOptions
        {
            Username = username, SecurePassword = password, Authentication = AuthenticationLevel.PacketPrivacy,
            Impersonation = ImpersonationLevel.Impersonate, EnablePrivileges = true, Timeout = Timeout
        });
        scope.Connect();
        return scope;
    }

    public IReadOnlyList<RemoteDeviceService> ReadServices(string target, string username, SecureString password)
    {
        var scope = Connect(target, @"root\cimv2", username, password);
        var rows = new List<RemoteDeviceService>();
        using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name, DisplayName, State, StartMode FROM Win32_Service"),
                   new EnumerationOptions { Timeout = Timeout }))
        using (var services = searcher.Get())
        {
            foreach (ManagementObject service in services)
            using (service)
            {
                var name = Convert.ToString(service["Name"]) ?? "";
                var display = Convert.ToString(service["DisplayName"]) ?? "";
                if (!Allowed(name) && !display.Contains("TeamViewer", StringComparison.OrdinalIgnoreCase) &&
                    !display.Contains("AnyDesk", StringComparison.OrdinalIgnoreCase) &&
                    !display.Contains("Print Spooler", StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add(new RemoteDeviceService(name, display, Convert.ToString(service["State"]) ?? "",
                    Convert.ToString(service["StartMode"]) ?? "", ""));
            }
        }
        if (!rows.Any(row => row.Name.Equals("Spooler", StringComparison.OrdinalIgnoreCase)))
            rows.Add(new RemoteDeviceService("Spooler", "Print Spooler", "Not installed", "", "Print Spooler was not found."));
        using (var searcher = new ManagementObjectSearcher(scope,
                   new ObjectQuery("SELECT ProcessId FROM Win32_Process WHERE Name = 'AnyDesk.exe'"),
                   new EnumerationOptions { Timeout = Timeout }))
        using (var processes = searcher.Get())
        {
            var pids = new List<string>();
            foreach (ManagementObject process in processes)
                using (process) pids.Add(Convert.ToString(process["ProcessId"]) ?? "");
            rows.Add(new RemoteDeviceService("AnyDesk.exe", "AnyDesk process", pids.Count > 0 ? "Running" : "Not running",
                "Process", pids.Count > 0 ? $"PID: {string.Join(", ", pids)}. Check-only." : "Check-only.", true));
        }
        return rows;
    }

    public string RunService(string target, string username, SecureString password, string name, bool restart)
    {
        if (!Allowed(name)) throw new InvalidOperationException("Only Spooler, TeamViewer and AnyDesk services can be controlled.");
        var scope = Connect(target, @"root\cimv2", username, password);
        var escaped = name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal);
        using var searcher = new ManagementObjectSearcher(scope,
            new ObjectQuery($"SELECT * FROM Win32_Service WHERE Name = '{escaped}'"), new EnumerationOptions { Timeout = Timeout });
        using var matches = searcher.Get();
        using var service = matches.Cast<ManagementObject>().FirstOrDefault()
            ?? throw new InvalidOperationException("The selected service was not found.");
        if (Convert.ToString(service["StartMode"]) == "Disabled") throw new InvalidOperationException("The service is disabled.");
        if (restart && Convert.ToString(service["State"]) == "Running")
        {
            InvokeService(service, "StopService");
            WaitForState(service, "Stopped");
        }
        if (Convert.ToString(service["State"]) != "Running")
        {
            InvokeService(service, "StartService");
            WaitForState(service, "Running");
        }
        return $"{name} is running on {target}.";
    }

    private static bool Allowed(string name) =>
        name.Equals("Spooler", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("TeamViewer", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AnyDesk", StringComparison.OrdinalIgnoreCase);

    private static void InvokeService(ManagementObject service, string method)
    {
        using var output = service.InvokeMethod(method, null, null);
        EnsureSuccess(output, method);
    }

    private static void WaitForState(ManagementObject service, string state)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        do
        {
            Thread.Sleep(500);
            service.Get();
            if (Convert.ToString(service["State"]) == state) return;
        } while (DateTime.UtcNow < deadline);
        throw new TimeoutException($"Timed out waiting for service state {state}.");
    }

    public string CheckRdp(string target, string username, SecureString password)
    {
        var registryScope = Connect(target, @"root\default", username, password);
        var firewallScope = Connect(target, @"root\standardcimv2", username, password);
        using var registry = new ManagementClass(registryScope, new ManagementPath("StdRegProv"), null);
        var deny = ReadDword(registry, TerminalServer, "fDenyTSConnections");
        var rules = QueryFirewall(firewallScope, "SELECT * FROM MSFT_NetFirewallRule WHERE DisplayGroup = 'Remote Desktop'");
        try
        {
            return $"RDP: {(deny == 0 ? "Enabled" : "Disabled")}; {rules.Count(rule => Convert.ToInt32(rule["Enabled"]) == 1)} enabled of {rules.Count} Remote Desktop firewall rule(s).";
        }
        finally { foreach (var rule in rules) rule.Dispose(); }
    }

    public string EnableRdp(string target, string username, SecureString password)
    {
        var registryScope = Connect(target, @"root\default", username, password);
        var firewallScope = Connect(target, @"root\standardcimv2", username, password);
        using var registry = new ManagementClass(registryScope, new ManagementPath("StdRegProv"), null);
        var rules = QueryFirewall(firewallScope, "SELECT * FROM MSFT_NetFirewallRule WHERE DisplayGroup = 'Remote Desktop'");
        try
        {
            if (rules.Count == 0) throw new InvalidOperationException("No Remote Desktop firewall rules were found; no settings changed.");
            try
            {
                WriteDword(registry, TerminalServer, "fDenyTSConnections", 0);
                WriteDword(registry, TerminalServer + @"\WinStations\RDP-Tcp", "UserAuthentication", 1);
                foreach (var rule in rules)
                {
                    if (Convert.ToInt32(rule["Enabled"]) == 1) continue;
                    rule["Enabled"] = (ushort)1;
                    rule.Put();
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"RDP or firewall settings may have been partially changed: {exception.Message}", exception);
            }
            return $"RDP and {rules.Count} Remote Desktop firewall rule(s) enabled. Test the connection.";
        }
        finally { foreach (var rule in rules) rule.Dispose(); }
    }

    public string EnableWinRm(string target, string username, SecureString password)
    {
        var scope = Connect(target, @"root\cimv2", username, password);
        using var processClass = new ManagementClass(scope, new ManagementPath("Win32_Process"), null);
        using var args = processClass.GetMethodParameters("Create");
        args["CommandLine"] = "cmd.exe /d /c winrm quickconfig -force";
        using var result = processClass.InvokeMethod("Create", args, null);
        var code = Convert.ToUInt32(result["ReturnValue"]);
        if (code != 0) throw new InvalidOperationException($"Could not start WinRM setup (WMI return {code}).");
        var pid = Convert.ToUInt32(result["ProcessId"]);
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (IsProcessRunning(scope, pid) && DateTime.UtcNow < deadline) Thread.Sleep(500);
        if (DateTime.UtcNow >= deadline)
            throw new TimeoutException("Timed out waiting for WinRM setup. The target may still be configuring WinRM; check before retrying.");
        using var searcher = new ManagementObjectSearcher(scope,
            new ObjectQuery("SELECT State FROM Win32_Service WHERE Name = 'WinRM'"),
            new EnumerationOptions { Timeout = Timeout });
        using var services = searcher.Get();
        string? state = null;
        foreach (ManagementObject service in services)
            using (service) state = Convert.ToString(service["State"]);
        if (state != "Running") throw new InvalidOperationException($"WinRM setup finished but its service is {state ?? "not found"}. Check the target configuration.");

        var registryScope = Connect(target, @"root\default", username, password);
        using var registry = new ManagementClass(registryScope, new ManagementPath("StdRegProv"), null);
        const string listenerPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WSMAN\Listener";
        using var enumParams = registry.GetMethodParameters("EnumKey");
        enumParams["hDefKey"] = Hklm;
        enumParams["sSubKeyName"] = listenerPath;
        using var enumResult = registry.InvokeMethod("EnumKey", enumParams, null);
        EnsureSuccess(enumResult, "read WinRM listeners");
        var http = false;
        foreach (var listener in (string[]?)enumResult["sNames"] ?? [])
        {
            using var input = registry.GetMethodParameters("GetStringValue");
            input["hDefKey"] = Hklm;
            input["sSubKeyName"] = listenerPath + "\\" + listener;
            input["sValueName"] = "Transport";
            using var output = registry.InvokeMethod("GetStringValue", input, null);
            EnsureSuccess(output, "read WinRM listener transport");
            if (string.Equals(Convert.ToString(output["sValue"]), "HTTP", StringComparison.OrdinalIgnoreCase)) http = true;
        }
        if (!http) throw new InvalidOperationException("WinRM service is running, but no HTTP listener was found. Check the target.");
        var firewallScope = Connect(target, @"root\standardcimv2", username, password);
        var rules = QueryFirewall(firewallScope, "SELECT * FROM MSFT_NetFirewallRule WHERE Name LIKE 'WINRM-HTTP-In-TCP%'");
        try
        {
            var enabled = rules.Count(rule => Convert.ToInt32(rule["Enabled"]) == 1);
            return enabled > 0
                ? $"WinRM service is running and an HTTP listener is configured; {enabled} matching firewall rule(s) enabled. Review firewall policy."
                : "WinRM service is running and an HTTP listener is configured, but no enabled matching firewall rule was found. Check firewall policy.";
        }
        finally { foreach (var rule in rules) rule.Dispose(); }
    }

    private static bool IsProcessRunning(ManagementScope scope, uint pid)
    {
        using var searcher = new ManagementObjectSearcher(scope,
            new ObjectQuery($"SELECT ProcessId FROM Win32_Process WHERE ProcessId = {pid}"),
            new EnumerationOptions { Timeout = Timeout });
        using var items = searcher.Get();
        return items.Count > 0;
    }

    private static List<ManagementObject> QueryFirewall(ManagementScope scope, string query)
    {
        using var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query),
            new EnumerationOptions { Timeout = Timeout });
        using var collection = searcher.Get();
        return collection.Cast<ManagementObject>().ToList();
    }

    private static uint ReadDword(ManagementClass registry, string key, string name)
    {
        using var input = registry.GetMethodParameters("GetDWORDValue");
        input["hDefKey"] = Hklm; input["sSubKeyName"] = key; input["sValueName"] = name;
        using var output = registry.InvokeMethod("GetDWORDValue", input, null);
        EnsureSuccess(output, $"read {name}");
        return Convert.ToUInt32(output["uValue"]);
    }

    private static void WriteDword(ManagementClass registry, string key, string name, uint value)
    {
        using var input = registry.GetMethodParameters("SetDWORDValue");
        input["hDefKey"] = Hklm; input["sSubKeyName"] = key; input["sValueName"] = name; input["uValue"] = value;
        using var output = registry.InvokeMethod("SetDWORDValue", input, null);
        EnsureSuccess(output, $"set {name}");
    }

    private static void EnsureSuccess(ManagementBaseObject output, string action)
    {
        var code = Convert.ToUInt32(output["ReturnValue"]);
        if (code != 0) throw new InvalidOperationException($"Could not {action} (WMI return {code}).");
    }
}
