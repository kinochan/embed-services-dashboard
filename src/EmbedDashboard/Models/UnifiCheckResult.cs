namespace EmbedDashboard.Models;

public sealed record UnifiCheckResult(string SiteId, IReadOnlyList<UnifiClientMatch> Results);

public sealed record UnifiClientMatch(
    string Ip,
    string Status,
    string AccessPoint,
    string MacAddress,
    string AccessPointUptime,
    string RadioRetries,
    string HealthError);

public sealed record UnifiCertificateInfo(
    string Fingerprint,
    string Subject,
    string Expires,
    string CertificateErrors);

public sealed record UnifiCandidate(string Origin, string Subject);
