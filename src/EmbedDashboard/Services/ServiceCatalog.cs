namespace EmbedDashboard.Services;

public sealed record ServiceDefinition(
    string Name,
    string DisplayName,
    string Group,
    bool MonitorOnly = false);

public static class ServiceCatalog
{
    public static IReadOnlyList<ServiceDefinition> All { get; } =
    [
        new("ECSGenSvc", "EMBED General Service", "Core"),
        new("EmbedAPI", "EMBED API", "API"),
        new("ECS-KioskService", "EMBED Kiosk Service", "Core"),
        new("EcsReportsService", "EMBED Reports Service", "Core"),
        new("ECSInterface", "EMBED Interface Service", "Core"),
        new("ECS-CenterEdgeGatewaySvc", "CenterEdge Gateway", "API"),
        new("Embed-ESP", "EMBED ESP Service", "API"),
        new("MSSQLSERVER", "SQL Server", "SQL"),
        new("SQLBrowser", "SQL Browser", "SQL"),
        new("FileZilla Server", "FileZilla Server", "FTP"),
        new("TeamViewer", "TeamViewer", "Remote", MonitorOnly: true),
        new("AnyDesk", "AnyDesk", "Remote", MonitorOnly: true)
    ];

    private static readonly string[] StartOrder =
    [
        "MSSQLSERVER",
        "SQLBrowser",
        "ECSGenSvc",
        "ECSInterface",
        "EcsReportsService",
        "ECS-KioskService",
        "EmbedAPI",
        "Embed-ESP",
        "ECS-CenterEdgeGatewaySvc"
    ];

    public static IReadOnlyList<ServiceDefinition> GetControllableInOrder(bool reverse = false)
    {
        var ordered = All
            .Where(service => !service.MonitorOnly)
            .OrderBy(service =>
            {
                var index = Array.IndexOf(StartOrder, service.Name);
                return index < 0 ? int.MaxValue : index;
            })
            .ToList();

        if (reverse)
        {
            ordered.Reverse();
        }

        return ordered;
    }
}
