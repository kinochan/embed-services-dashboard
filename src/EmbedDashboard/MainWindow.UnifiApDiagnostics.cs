using System.IO;
using System.Windows;
using EmbedDashboard.Services;
using Renci.SshNet;

namespace EmbedDashboard;

public partial class MainWindow
{
    private CancellationTokenSource? _apLogCancellation;
    private DateTimeOffset? _apLogClearBefore;

    private async void NetworkApCollection_Click(object sender, RoutedEventArgs e)
    {
        if (_apLogCancellation is not null)
        {
            StopApLogCollection();
            return;
        }

        if (AccessPointRows.Count == 0)
        {
            NetworkApCollectionStatus.Text = "Add or load access points before starting AP log collection.";
            return;
        }
        var dialog = new UnifiApCollectionWindow(AccessPointRows) { Owner = this };
        if (dialog.ShowDialog() != true)
            return;

        var cancellation = new CancellationTokenSource();
        _apLogCancellation = cancellation;
        NetworkApCollectionButton.Content = "Stop AP logs";
        var acceptedKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rejectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var statuses = new List<string>();
                foreach (var target in dialog.Targets)
                {
                    if (cancellation.IsCancellationRequested)
                        break;
                    try
                    {
                        NetworkApCollectionStatus.Text = $"Collecting AP logs from {target.Display}...";
                        var result = await Task.Run(() => CollectApLogsAsync(target, dialog, acceptedKeys, rejectedKeys, cancellation.Token),
                            cancellation.Token);
                        if (cancellation.IsCancellationRequested)
                            break;
                        AddApLogEvents(result.Events);
                        statuses.Add($"{target.Display}: {result.Events.Count} parsed; {result.Unparsed} unsupported or ambiguous lines");
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        statuses.Add($"{target.Display}: failed: {exception.Message}");
                    }
                }
                if (!cancellation.IsCancellationRequested)
                {
                    NetworkApCollectionStatus.Text = string.Join(" | ", statuses) +
                        ". Logs may be incomplete or overwritten; polling repeats in 60 seconds.";
                    await Task.Delay(TimeSpan.FromSeconds(60), cancellation.Token);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (ReferenceEquals(_apLogCancellation, cancellation))
            {
                _apLogCancellation = null;
                NetworkApCollectionButton.Content = "Collect AP logs via SSH...";
                NetworkApCollectionStatus.Text = "AP log collection stopped.";
            }
            cancellation.Dispose();
        }
    }

    private void StopApLogCollection() => _apLogCancellation?.Cancel();

    private async Task<(IReadOnlyList<UnifiApLogEvent> Events, int Unparsed)> CollectApLogsAsync(
        UnifiApCollectionWindow.ApTarget target, UnifiApCollectionWindow settings,
        Dictionary<string, string> acceptedKeys, HashSet<string> rejectedKeys, CancellationToken cancellationToken)
    {
        using var key = settings.UsePrivateKey
            ? new PrivateKeyFile(settings.KeyPath, settings.Secret)
            : null;
        AuthenticationMethod authentication = key is null
            ? new PasswordAuthenticationMethod(settings.Username, settings.Secret)
            : new PrivateKeyAuthenticationMethod(settings.Username, key);
        var connection = new ConnectionInfo(target.Ip, settings.Username, authentication)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        using var client = new SshClient(connection);
        string? keyError = null;
        client.HostKeyReceived += (_, args) =>
        {
            var fingerprint = "SHA256:" + args.FingerPrintSHA256;
            if (rejectedKeys.Contains(target.Ip))
            {
                args.CanTrust = false;
                keyError = "SSH host key was not accepted; restart AP collection to retry.";
                return;
            }
            if (acceptedKeys.TryGetValue(target.Ip, out var accepted))
            {
                args.CanTrust = string.Equals(accepted, fingerprint, StringComparison.Ordinal);
                if (!args.CanTrust)
                    keyError = "SSH host key changed; connection refused.";
                return;
            }
            args.CanTrust = Dispatcher.Invoke(() => !cancellationToken.IsCancellationRequested &&
                MessageBox.Show(this,
                    $"Verify this fingerprint using a trusted source before accepting it:\n\n{target.Display}\n{fingerprint}\n\nAccept for this session?",
                    "Verify AP SSH host key", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes);
            if (args.CanTrust)
                acceptedKeys[target.Ip] = fingerprint;
            else
            {
                rejectedKeys.Add(target.Ip);
                keyError = "SSH host key was not accepted.";
            }
        };
        try
        {
            await client.ConnectAsync(cancellationToken);
        }
        catch (Exception exception) when (keyError is not null)
        {
            throw new InvalidOperationException(keyError, exception);
        }
        using var command = client.CreateCommand("logread | tail -n 2000 | cut -c 1-4096");
        command.CommandTimeout = TimeSpan.FromSeconds(20);
        await command.ExecuteAsync(cancellationToken);
        if (command.ExitStatus != 0 || !string.IsNullOrWhiteSpace(command.Error))
            throw new IOException($"logread failed: {command.Error.Trim()} (exit {command.ExitStatus?.ToString() ?? "unknown"}).");

        var collectedAt = DateTimeOffset.Now;
        var events = new List<UnifiApLogEvent>();
        var unparsed = 0;
        using var reader = new StringReader(command.Result);
        while (reader.ReadLine() is { } line)
        {
            if (UnifiApLogParser.TryParse(line, target.Ip, target.Name, collectedAt, settings.Timezone, out var item))
                events.Add(item!);
            else if (line.Contains("hostapd", StringComparison.OrdinalIgnoreCase) ||
                     line.Contains("stahtd", StringComparison.OrdinalIgnoreCase) ||
                     line.Contains("kernel", StringComparison.OrdinalIgnoreCase))
                unparsed++;
        }
        return (events, unparsed);
    }

    private void AddApLogEvents(IReadOnlyList<UnifiApLogEvent> events)
    {
        var cutoff = DateTimeOffset.Now.AddHours(-24);
        var existing = _networkApEvents.Select(item => (item.AccessPointIp, item.EventAt, item.RawLine)).ToHashSet();
        var changed = false;
        foreach (var item in events)
        {
            if (item.EventAt >= cutoff && (_apLogClearBefore is null || item.EventAt > _apLogClearBefore) &&
                existing.Add((item.AccessPointIp, item.EventAt, item.RawLine)))
            {
                _networkApEvents.Add(item);
                changed = true;
            }
        }
        if (!changed)
            return;
        _networkApEvents.Sort((left, right) => right.EventAt.CompareTo(left.EventAt));
        if (_networkApEvents.Count > NetworkEventLimit)
            _networkApEvents.RemoveRange(NetworkEventLimit, _networkApEvents.Count - NetworkEventLimit);
        if (_networkHistoryEnabled)
            MarkNetworkHistoryDirty();
    }
}
