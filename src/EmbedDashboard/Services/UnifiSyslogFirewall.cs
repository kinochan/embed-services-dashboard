using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace EmbedDashboard.Services;

internal static class UnifiSyslogFirewall
{
    internal static bool TryParseEndpoint(string sender, string portText, out IPAddress address, out int port)
    {
        address = IPAddress.None;
        if (!IPAddress.TryParse(sender.Trim(), out var parsed) ||
            parsed.AddressFamily != AddressFamily.InterNetwork ||
            parsed.Equals(IPAddress.Any) || parsed.Equals(IPAddress.Broadcast) ||
            parsed.GetAddressBytes()[0] >= 224 ||
            !int.TryParse(portText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
            port is < 1 or > 65535)
        {
            port = 0;
            return false;
        }

        address = parsed;
        return true;
    }

    internal static string CreateScript(IPAddress address, int port)
    {
        if (!TryParseEndpoint(address.ToString(), port.ToString(CultureInfo.InvariantCulture), out _, out _))
            throw new ArgumentException("A unicast IPv4 address and UDP port from 1 to 65535 are required.");

        var name = $"EmbedDashboard-UniFiSyslog-{port}-{address}";
        return $$"""
            $ErrorActionPreference = 'Stop'
            $ProgressPreference = 'SilentlyContinue'
            trap { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }
            $name = '{{name}}'
            $existing = @(Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -eq $name)
            if ($existing.Count -gt 0) {
                Write-Output 'A rule with this name already exists. No changes were made; review it in Windows Firewall.'
                return
            }
            New-NetFirewallRule -Name $name -DisplayName 'EMBED Dashboard UniFi syslog UDP {{port}} from {{address}}' `
                -Direction Inbound -Action Allow -Enabled True -Profile Any -Protocol UDP `
                -LocalPort {{port}} -RemoteAddress '{{address}}' | Out-Null
            Write-Output 'Firewall rule created. Send a new UniFi test event; other firewall policy may still block it.'
            """;
    }

    internal static async Task<string> CreateAsync(IPAddress address, int port)
    {
        var script = CreateScript(address, port);
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("Could not start Windows PowerShell.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var message = (await output).Trim();
        var errorText = (await error).Trim();
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"PowerShell exited with code {process.ExitCode}: {(errorText.Length > 0 ? errorText : message)}");
        if (message.Length == 0)
            throw new InvalidOperationException("PowerShell did not report whether the firewall rule was created.");
        return errorText.Length > 0 ? $"{message} Details: {errorText}" : message;
    }
}
