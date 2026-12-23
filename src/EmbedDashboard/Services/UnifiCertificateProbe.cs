using System.Net.Security;
using System.Net.Sockets;
using System.IO;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using EmbedDashboard.Models;

namespace EmbedDashboard.Services;

public sealed class UnifiCertificateProbe
{
    public async Task<UnifiCertificateInfo> ReadAsync(
        Uri origin,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        await client.ConnectAsync(origin.DnsSafeHost, origin.Port, timeout.Token).ConfigureAwait(false);

        X509Certificate2? certificate = null;
        var policyErrors = SslPolicyErrors.None;
        try
        {
            using var stream = new SslStream(
                client.GetStream(),
                leaveInnerStreamOpen: false,
                (_, presentedCertificate, _, errors) =>
                {
                    policyErrors = errors;
                    if (presentedCertificate is null)
                    {
                        return false;
                    }

                    certificate = X509CertificateLoader.LoadCertificate(presentedCertificate.GetRawCertData());
                    return true;
                });
            await stream.AuthenticateAsClientAsync(
                    new SslClientAuthenticationOptions { TargetHost = origin.DnsSafeHost },
                    timeout.Token)
                .ConfigureAwait(false);
            if (certificate is null)
            {
                throw new InvalidOperationException("The server did not present a TLS certificate.");
            }

            return new UnifiCertificateInfo(
                Convert.ToHexString(SHA256.HashData(certificate.RawData)),
                certificate.Subject,
                certificate.NotAfter.ToString("yyyy-MM-dd HH:mm:ss"),
                policyErrors.ToString());
        }
        finally
        {
            certificate?.Dispose();
        }
    }

    public async Task<(IReadOnlyList<UnifiCandidate> Candidates, IReadOnlyList<string> Failures)> FindLocalAsync(
        CancellationToken cancellationToken = default)
    {
        var candidates = new List<UnifiCandidate>();
        var failures = new List<string>();
        foreach (var port in new[] { 11143, 8443 })
        {
            cancellationToken.ThrowIfCancellationRequested();
            var origin = new Uri($"https://127.0.0.1:{port}");
            try
            {
                var certificate = await ReadAsync(origin, cancellationToken).ConfigureAwait(false);
                candidates.Add(new UnifiCandidate(origin.GetLeftPart(UriPartial.Authority), certificate.Subject));
            }
            catch (Exception exception) when (exception is SocketException or IOException or AuthenticationException or OperationCanceledException or TimeoutException)
            {
                if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                failures.Add($"Port {port}: {exception.Message}");
            }
        }

        return (candidates, failures);
    }
}
