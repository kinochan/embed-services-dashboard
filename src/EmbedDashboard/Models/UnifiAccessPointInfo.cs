namespace EmbedDashboard.Models;

public sealed record UnifiAccessPointInfo(
    string Ip, string Name, string Model, string Firmware, string State,
    string Uptime, string Cpu, string Memory, string Traffic,
    string Radio24, string Radio5, string Retries, string Networks,
    string RawApiJson = "");

public sealed record UnifiAccessPointResult(
    string SiteId, IReadOnlyList<UnifiAccessPointInfo> Devices, IReadOnlyList<string> Warnings);
