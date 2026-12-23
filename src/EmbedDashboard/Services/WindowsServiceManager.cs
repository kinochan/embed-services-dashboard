using System.ServiceProcess;

namespace EmbedDashboard.Services;

public sealed record ServiceSnapshot(
    string Name,
    string Status,
    bool IsInstalled,
    string? Error = null,
    ServiceResourceMetrics? Metrics = null);

public enum ServiceAction
{
    Start,
    Stop,
    Restart
}

public sealed class WindowsServiceManager
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);
    private readonly ServiceResourceSampler _resourceSampler = new();

    public IReadOnlyList<ServiceSnapshot> GetStatuses(IReadOnlySet<string> monitoredNames)
    {
        var controllers = ServiceController.GetServices();

        try
        {
            var byName = controllers.ToDictionary(
                controller => controller.ServiceName,
                StringComparer.OrdinalIgnoreCase);

            var snapshots = ServiceCatalog.All
                .Select(definition => !byName.ContainsKey(definition.Name)
                    ? new ServiceSnapshot(definition.Name, "Not installed", false)
                    : monitoredNames.Contains(definition.Name)
                        ? GetStatus(definition, byName)
                        : new ServiceSnapshot(definition.Name, "Monitoring off", true))
                .ToArray();
            var runningNames = snapshots.Where(snapshot => snapshot.Status == "Running")
                .Select(snapshot => snapshot.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var metrics = _resourceSampler.Collect(runningNames);
            return snapshots.Select(snapshot => metrics.TryGetValue(snapshot.Name, out var resource)
                ? snapshot with { Metrics = resource }
                : snapshot).ToArray();
        }
        finally
        {
            foreach (var controller in controllers)
            {
                controller.Dispose();
            }
        }
    }

    public void Execute(ServiceDefinition definition, ServiceAction action)
    {
        if (definition.MonitorOnly)
        {
            throw new InvalidOperationException($"{definition.DisplayName} is monitor-only.");
        }

        using var controller = new ServiceController(definition.Name);
        controller.Refresh();

        switch (action)
        {
            case ServiceAction.Start:
                Start(controller);
                break;
            case ServiceAction.Stop:
                Stop(controller);
                break;
            case ServiceAction.Restart:
                if (controller.Status != ServiceControllerStatus.Stopped)
                {
                    Stop(controller);
                }

                Start(controller);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported service action.");
        }
    }

    private static ServiceSnapshot GetStatus(
        ServiceDefinition definition,
        IReadOnlyDictionary<string, ServiceController> byName)
    {
        if (!byName.TryGetValue(definition.Name, out var controller))
        {
            return new ServiceSnapshot(definition.Name, "Not installed", false);
        }

        try
        {
            controller.Refresh();
            return new ServiceSnapshot(definition.Name, controller.Status.ToString(), true);
        }
        catch (Exception exception)
        {
            return new ServiceSnapshot(definition.Name, "Error", true, exception.Message);
        }
    }

    private static void Start(ServiceController controller)
    {
        controller.Refresh();
        if (controller.Status == ServiceControllerStatus.Running)
        {
            return;
        }

        controller.Start();
        controller.WaitForStatus(ServiceControllerStatus.Running, OperationTimeout);
    }

    private static void Stop(ServiceController controller)
    {
        controller.Refresh();
        if (controller.Status == ServiceControllerStatus.Stopped)
        {
            return;
        }

        controller.Stop();
        controller.WaitForStatus(ServiceControllerStatus.Stopped, OperationTimeout);
    }
}
