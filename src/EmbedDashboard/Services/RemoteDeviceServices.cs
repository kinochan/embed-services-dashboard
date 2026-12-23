using System.Management;
using System.ServiceProcess;

namespace EmbedDashboard.Services;

public sealed record RemoteDeviceService(string Name, string Display, string Status, string Startup, string Detail, bool IsProcess = false);

public sealed class RemoteDeviceServices
{
    public IReadOnlyList<RemoteDeviceService> Read(string target)
    {
        var result = new List<RemoteDeviceService>();
        var controllers = ServiceController.GetServices(target);
        try
        {
            foreach (var controller in controllers)
            {
                if (!Allowed(controller.ServiceName, controller.DisplayName)) continue;
                try
                {
                    result.Add(new RemoteDeviceService(controller.ServiceName, controller.DisplayName,
                        controller.Status.ToString(), controller.StartType.ToString(), ""));
                }
                catch (Exception exception)
                {
                    result.Add(new RemoteDeviceService(controller.ServiceName, controller.DisplayName,
                        "Error", "", exception.Message));
                }
            }
        }
        finally
        {
            foreach (var controller in controllers) controller.Dispose();
        }
        try
        {
            var scope = new ManagementScope($@"\\{target}\root\cimv2",
                new ConnectionOptions { Timeout = TimeSpan.FromSeconds(15), Impersonation = ImpersonationLevel.Impersonate });
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT ProcessId FROM Win32_Process WHERE Name = 'AnyDesk.exe'"),
                new EnumerationOptions { Timeout = TimeSpan.FromSeconds(15) });
            using var processes = searcher.Get();
            var pids = new List<string>();
            foreach (ManagementObject process in processes)
            {
                using (process) pids.Add(Convert.ToString(process["ProcessId"]) ?? "");
            }
            result.Add(new RemoteDeviceService("AnyDesk.exe", "AnyDesk process",
                pids.Count > 0 ? "Running" : "Not running", "Process",
                pids.Count > 0 ? $"PID: {string.Join(", ", pids)}. Check-only." : "Check-only.", true));
        }
        catch (Exception exception)
        {
            result.Add(new RemoteDeviceService("AnyDesk.exe", "AnyDesk process", "Error", "Process",
                $"Could not query process: {exception.Message}", true));
        }
        return result;
    }

    public void Execute(string target, RemoteDeviceService service, ServiceAction action)
    {
        if (service.IsProcess || !Allowed(service.Name, service.Display))
            throw new InvalidOperationException("Only TeamViewer, AnyDesk and Print Spooler services can be controlled.");
        using var controller = new ServiceController(service.Name, target);
        controller.Refresh();
        if (!Allowed(controller.ServiceName, controller.DisplayName))
            throw new InvalidOperationException("The selected service is not allowed.");
        if (action is ServiceAction.Start or ServiceAction.Restart && controller.StartType == ServiceStartMode.Disabled)
            throw new InvalidOperationException("The service is disabled.");
        if (action is ServiceAction.Stop or ServiceAction.Restart && controller.Status != ServiceControllerStatus.Stopped)
        {
            controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));
        }
        if (action is ServiceAction.Start or ServiceAction.Restart)
        {
            controller.Refresh();
            if (controller.Status != ServiceControllerStatus.Running)
            {
                controller.Start();
                controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
            }
        }
    }

    private static bool Allowed(string name, string display) =>
        name.Equals("Spooler", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("TeamViewer", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("AnyDesk", StringComparison.OrdinalIgnoreCase) ||
        display.StartsWith("TeamViewer", StringComparison.OrdinalIgnoreCase) ||
        display.StartsWith("AnyDesk", StringComparison.OrdinalIgnoreCase);
}
