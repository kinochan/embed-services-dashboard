using System.Management;

namespace EmbedDashboard.Services;

public sealed class DeviceSessionService
{
    public IReadOnlyList<int> GetInteractiveSessionIds(string target)
    {
        var options = new ConnectionOptions
        {
            Impersonation = ImpersonationLevel.Impersonate,
            EnablePrivileges = true,
            Timeout = TimeSpan.FromSeconds(15)
        };
        var scope = new ManagementScope($@"\\{target}\root\cimv2", options);
        scope.Connect();
        using var searcher = new ManagementObjectSearcher(scope,
            new ObjectQuery("SELECT SessionId FROM Win32_Process WHERE Name = 'explorer.exe'"),
            new EnumerationOptions { Timeout = TimeSpan.FromSeconds(15) });
        using var processes = searcher.Get();
        var ids = new HashSet<int>();
        foreach (ManagementObject process in processes)
        {
            using (process)
            {
                var id = Convert.ToInt32(process["SessionId"]);
                if (id > 0) ids.Add(id);
            }
        }
        return ids.Order().ToArray();
    }
}
