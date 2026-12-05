using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using EmbedDashboard.Models;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow
{
    private const int NetworkEventLimit = 10000;
    private readonly NetworkCollectionSettingsStore _networkCollectionSettingsStore;
    private readonly ObservableCollection<UnifiLogEvent> _networkEvents = [];
    private HashSet<string> _networkReaderMacs = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _networkReaderIps = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _networkAccessPointIps = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _networkAccessPointNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _networkTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private ICollectionView? _networkEventView;
    private CancellationTokenSource? _networkCancellation;
    private UdpClient? _networkSocket;
    private DateTimeOffset? _networkCoverageStart;
    private DateTimeOffset? _networkCoverageEnd;
    private DateTimeOffset _networkWindowStart;
    private int _networkMalformed;
    private int _networkEvicted;
    private string _networkListenerStatus = "Collection stopped.";
    private bool _networkSettingsLoaded;

    private void InitializeNetworkDiagnostics()
    {
        _networkEventView = CollectionViewSource.GetDefaultView(_networkEvents);
        _networkEventView.Filter = item =>
        {
            if (item is not UnifiLogEvent logEvent || logEvent.ReceivedAt < _networkWindowStart)
                return false;
            if (NetworkListedDevicesOnly.IsChecked == true && !MatchesListedNetworkDevice(logEvent))
                return false;
            var filter = NetworkEventFilter.Text.Trim();
            return filter.Length == 0 ||
                   $"{logEvent.Name} {logEvent.ClientMac} {logEvent.AccessPoint} {logEvent.Signal} {logEvent.Reason} {logEvent.Message}"
                       .Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                   logEvent.RawCef.Contains(filter, StringComparison.OrdinalIgnoreCase);
        };
        NetworkTimelineGrid.ItemsSource = _networkEventView;
        _networkTimer.Tick += (_, _) => UpdateNetworkDiagnostics();
        _networkTimer.Start();

        try
        {
            var settings = _networkCollectionSettingsStore.Load();
            if (settings is null)
                return;
            if (!TryParseNetworkEndpoint(settings.BindAddress, settings.SenderAddress,
                    settings.Port.ToString(CultureInfo.InvariantCulture), out _, out _, out _))
                throw new InvalidDataException("Saved bind address, sender address, or port is invalid.");

            NetworkBindInput.Text = settings.BindAddress;
            NetworkSenderInput.Text = settings.SenderAddress;
            NetworkPortInput.Text = settings.Port.ToString(CultureInfo.InvariantCulture);
            NetworkAutoStart.IsChecked = settings.AutoStart;
            NetworkSettingsStatus.Text = settings.AutoStart
                ? "Saved settings loaded; collection will start when the dashboard opens."
                : "Saved settings loaded; automatic collection is off.";
            if (settings.AutoStart)
                Loaded += NetworkAutoStart_Loaded;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            NetworkSettingsStatus.Text = $"Could not load network collection settings: {exception.Message}";
        }
        finally
        {
            _networkSettingsLoaded = true;
        }
    }

    private async void NetworkAutoStart_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= NetworkAutoStart_Loaded;
        await StartNetworkDiagnosticsAsync();
    }

    private void NetworkEventFilter_Changed(object sender, TextChangedEventArgs e) => _networkEventView?.Refresh();

    private void NetworkListedDevicesOnly_Changed(object sender, RoutedEventArgs e)
    {
        if (_networkEventView is not null)
            UpdateNetworkDiagnostics();
    }

    private bool MatchesListedNetworkDevice(UnifiLogEvent logEvent)
    {
        if (logEvent.HasClientIdentity || logEvent.ClientMac.Length > 0 || logEvent.ClientIp.Length > 0)
        {
            if (logEvent.ClientMac.Length > 0 && _networkReaderMacs.Contains(logEvent.ClientMac))
                return true;
            return _networkReaderIps.TryGetValue(logEvent.ClientIp, out var readerMac) &&
                   CanMatchReaderByIp(logEvent.ClientMac, readerMac);
        }

        if (logEvent.DeviceIp.Length > 0)
            return _networkAccessPointIps.Contains(logEvent.DeviceIp);
        return logEvent.DeviceName.Length > 0 && _networkAccessPointNames.Contains(logEvent.DeviceName);
    }

    private static bool CanMatchReaderByIp(string eventMac, string readerMac) =>
        readerMac.Length == 0 || eventMac.Length == 0;

    private void NetworkEventRow_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow { Item: UnifiLogEvent logEvent })
            new NetworkEventDetailsWindow(logEvent) { Owner = this }.Show();
    }

    private void NetworkEventWindow_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_networkEventView is not null)
            UpdateNetworkDiagnostics();
    }

    private static bool TryParseNetworkEndpoint(string? bindText, string? senderText, string? portText,
        out IPAddress bind, out IPAddress expectedSender, out int port)
    {
        bind = IPAddress.None;
        expectedSender = IPAddress.None;
        port = 0;
        if (!IPAddress.TryParse(bindText?.Trim(), out var parsedBind) ||
            parsedBind.AddressFamily != AddressFamily.InterNetwork ||
            !UnifiSyslogFirewall.TryParseEndpoint(senderText ?? "", portText ?? "", out expectedSender, out port))
            return false;
        bind = parsedBind;
        return true;
    }

    private void SaveNetworkCollectionSettings(IPAddress bind, IPAddress sender, int port)
    {
        try
        {
            _networkCollectionSettingsStore.Save(new NetworkCollectionSettings
            {
                BindAddress = bind.ToString(),
                SenderAddress = sender.ToString(),
                Port = port,
                AutoStart = NetworkAutoStart.IsChecked == true
            });
            NetworkSettingsStatus.Text = NetworkAutoStart.IsChecked == true
                ? "Settings saved; collection will start when the dashboard opens."
                : "Settings saved; automatic collection is off.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            NetworkSettingsStatus.Text = $"Could not save network collection settings: {exception.Message}";
        }
    }

    private void NetworkAutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (_networkSettingsLoaded)
            NetworkSettingsStatus.Text = "Automatic startup changed; save collection settings to apply it next time.";
    }

    private void NetworkSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseNetworkEndpoint(NetworkBindInput.Text, NetworkSenderInput.Text, NetworkPortInput.Text,
                out var bind, out var expectedSender, out var port))
        {
            NetworkSettingsStatus.Text = "Enter a valid local bind IPv4, a unicast UniFi sender IPv4, and a UDP port from 1 to 65535 before saving.";
            return;
        }
        SaveNetworkCollectionSettings(bind, expectedSender, port);
    }

    private async void NetworkStart_Click(object sender, RoutedEventArgs e) =>
        await StartNetworkDiagnosticsAsync(saveSettings: true);

    private async Task StartNetworkDiagnosticsAsync(bool saveSettings = false)
    {
        if (_networkCancellation is not null)
            return;

        if (!TryParseNetworkEndpoint(NetworkBindInput.Text, NetworkSenderInput.Text, NetworkPortInput.Text,
                out var bind, out var expectedSender, out var port))
        {
            _networkListenerStatus = "Enter a valid local bind IPv4, a unicast UniFi sender IPv4, and a UDP port from 1 to 65535.";
            UpdateNetworkDiagnostics();
            return;
        }

        UdpClient socket;
        try
        {
            socket = new UdpClient(new IPEndPoint(bind, port));
        }
        catch (SocketException exception)
        {
            _networkListenerStatus = $"Could not start UDP listener: {exception.Message}";
            UpdateNetworkDiagnostics();
            return;
        }

        if (saveSettings)
            SaveNetworkCollectionSettings(bind, expectedSender, port);

        var cancellation = new CancellationTokenSource();
        _networkCancellation = cancellation;
        _networkSocket = socket;
        _networkEvents.Clear();
        _networkMalformed = 0;
        _networkEvicted = 0;
        _networkCoverageStart = DateTimeOffset.Now;
        _networkCoverageEnd = null;
        _networkListenerStatus = $"Listening on {bind}:{port} for {expectedSender}.";
        NetworkStartButton.IsEnabled = false;
        NetworkStopButton.IsEnabled = true;
        NetworkBindInput.IsEnabled = NetworkSenderInput.IsEnabled = NetworkPortInput.IsEnabled = false;
        UpdateNetworkDiagnostics();

        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                var packet = await socket.ReceiveAsync(cancellation.Token);
                if (!packet.RemoteEndPoint.Address.Equals(expectedSender))
                    continue;

                if (packet.Buffer.Length > 8192)
                {
                    _networkMalformed++;
                    continue;
                }

                string text;
                try
                {
                    text = new UTF8Encoding(false, true).GetString(packet.Buffer);
                }
                catch (DecoderFallbackException)
                {
                    _networkMalformed++;
                    continue;
                }

                if (!UnifiEventParser.TryParse(text, DateTimeOffset.Now, out var logEvent) || logEvent is null)
                {
                    _networkMalformed++;
                    continue;
                }

                _networkEvents.Insert(0, logEvent);
                if (_networkEvents.Count > NetworkEventLimit)
                {
                    var removed = _networkEvents[^1];
                    _networkEvents.RemoveAt(_networkEvents.Count - 1);
                    _networkEvicted++;
                    if (removed.ReceivedAt > _networkCoverageStart)
                        _networkCoverageStart = removed.ReceivedAt;
                }
                if (IsReaderDisconnect(logEvent))
                    UpdateNetworkDiagnostics();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (SocketException exception)
        {
            _networkListenerStatus = $"Listener failed: {exception.Message}";
        }
        finally
        {
            _networkCoverageEnd = DateTimeOffset.Now;
            if (cancellation.IsCancellationRequested)
                _networkListenerStatus = "Collection stopped.";
            socket.Dispose();
            cancellation.Dispose();
            _networkSocket = null;
            _networkCancellation = null;
            NetworkStartButton.IsEnabled = true;
            NetworkStopButton.IsEnabled = false;
            NetworkBindInput.IsEnabled = NetworkSenderInput.IsEnabled = NetworkPortInput.IsEnabled = true;
            UpdateNetworkDiagnostics();
        }
    }

    private void NetworkStop_Click(object sender, RoutedEventArgs e) => StopNetworkDiagnostics();

    private async void NetworkFirewall_Click(object sender, RoutedEventArgs e)
    {
        if (!UnifiSyslogFirewall.TryParseEndpoint(NetworkSenderInput.Text, NetworkPortInput.Text,
                out var address, out var port))
        {
            NetworkFirewallStatus.Text = "Enter a unicast UniFi sender IPv4 and a UDP port from 1 to 65535.";
            return;
        }

        if (MessageBox.Show(this,
                $"Allow inbound UDP port {port} from {address} on {Environment.MachineName} in all Windows Firewall profiles?\n\n" +
                "This creates a persistent port-based rule. Other applications listening on this port can also receive traffic from this address.",
                "Allow UniFi syslog", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            NetworkFirewallStatus.Text = "Firewall rule creation cancelled; no changes were made.";
            return;
        }

        NetworkFirewallButton.IsEnabled = false;
        NetworkFirewallStatus.Text = "Checking Windows Firewall...";
        try
        {
            NetworkFirewallStatus.Text = await UnifiSyslogFirewall.CreateAsync(address, port);
        }
        catch (Exception exception)
        {
            NetworkFirewallStatus.Text = $"Could not create firewall rule: {exception.Message}";
        }
        finally
        {
            NetworkFirewallButton.IsEnabled = true;
        }
    }

    private void StopNetworkDiagnostics()
    {
        _networkCancellation?.Cancel();
        _networkSocket?.Dispose();
    }

    private static bool IsReaderDisconnect(UnifiLogEvent logEvent) =>
        logEvent.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase);

    private void UpdateReaderDisconnectWarnings(DateTimeOffset now, ReaderRow[] readers)
    {
        var macGroups = readers.Select(reader => (Reader: reader, Mac: UnifiEventParser.NormalizeMac(reader.UnifiMac)))
            .Where(item => item.Mac.Length > 0)
            .GroupBy(item => item.Mac, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Reader).ToArray(),
                StringComparer.OrdinalIgnoreCase);
        var readersByIp = readers.Where(reader => PingMonitorService.IsCanonicalIpv4(reader.Ip.Trim()))
            .GroupBy(reader => reader.Ip.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<ReaderRow, (int Count, UnifiLogEvent Latest)>();
        var cutoff = now.AddMinutes(-5);
        foreach (var logEvent in _networkEvents)
        {
            if (logEvent.ReceivedAt < cutoff || logEvent.ReceivedAt > now || !IsReaderDisconnect(logEvent))
                continue;

            ReaderRow? reader = null;
            if (logEvent.ClientMac.Length > 0 && macGroups.TryGetValue(logEvent.ClientMac, out var matches))
            {
                if (matches.Length == 1)
                    reader = matches[0];
            }
            else if (readersByIp.TryGetValue(logEvent.ClientIp, out var ipReader) &&
                     CanMatchReaderByIp(logEvent.ClientMac, UnifiEventParser.NormalizeMac(ipReader.UnifiMac)))
                reader = ipReader;

            if (reader is null)
                continue;
            if (counts.TryGetValue(reader, out var existing))
                counts[reader] = (existing.Count + 1,
                    logEvent.ReceivedAt > existing.Latest.ReceivedAt ? logEvent : existing.Latest);
            else
                counts.Add(reader, (1, logEvent));
        }

        var warnings = counts.Where(item => item.Value.Count > 3)
            .OrderByDescending(item => item.Value.Latest.ReceivedAt)
            .Select(item =>
                $"Reader {item.Key.ReaderId} ({item.Key.Description}, {item.Key.Ip}): " +
                $"{item.Value.Count} disconnect events in 5 minutes; latest {item.Value.Latest.ReceivedAt:yyyy-MM-dd HH:mm:ss zzz}; " +
                $"AP: {(item.Value.Latest.AccessPoint.Length > 0 ? item.Value.Latest.AccessPoint : "not reported")}; " +
                $"reason: {(item.Value.Latest.Reason.Length > 0 ? item.Value.Latest.Reason : "not reported")}.")
            .ToArray();
        NetworkDisconnectWarnings.ItemsSource = warnings;
        NetworkDisconnectWarnings.Visibility = warnings.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NetworkDisconnectStatus.Text = readers.Length == 0
            ? "Repeated reader disconnects: load Readers to analyze collected events."
            : warnings.Length == 0
                ? "Repeated reader disconnects: no reader has more than 3 observed disconnect events in the last 5 minutes."
                : "Repeated reader disconnects: more than 3 observed events in the last 5 minutes:";
    }

    private void UpdateNetworkDiagnostics()
    {
        var now = DateTimeOffset.Now;
        var hours = NetworkEventWindow.SelectedIndex switch
        {
            0 => 3,
            1 => 6,
            3 => 24,
            _ => 12
        };
        _networkWindowStart = now.AddHours(-hours);
        var retentionCutoff = now.AddHours(-24);
        while (_networkEvents.Count > 0 && _networkEvents[^1].ReceivedAt < retentionCutoff)
            _networkEvents.RemoveAt(_networkEvents.Count - 1);
        var readers = ReaderRows.Where(row => !string.IsNullOrWhiteSpace(row.ReaderId)).ToArray();
        UpdateReaderDisconnectWarnings(now, readers);
        if (NetworkListedDevicesOnly.IsChecked == true)
        {
            _networkReaderMacs = readers.Select(row => UnifiEventParser.NormalizeMac(row.UnifiMac))
                .Where(mac => mac.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _networkReaderIps = readers
                .Where(row => PingMonitorService.IsCanonicalIpv4(row.Ip.Trim()))
                .GroupBy(row => row.Ip.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => UnifiEventParser.NormalizeMac(group.Single().UnifiMac),
                    StringComparer.OrdinalIgnoreCase);
            _networkAccessPointIps = AccessPointRows.Select(row => row.Ip.Trim())
                .Where(PingMonitorService.IsCanonicalIpv4).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _networkAccessPointNames = AccessPointRows
                .SelectMany(row => new[] { (Name: row.Name.Trim(), Ip: row.Ip), (Name: row.Unifi?.Name.Trim() ?? "", Ip: row.Ip) })
                .Where(item => item.Name.Length > 0)
                .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Select(item => item.Ip).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
                .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            NetworkDeviceFilterStatus.Text =
                $"Listed-device filter: {readers.Length} reader rows and {AccessPointRows.Count} access points loaded. " +
                "Unmatched or unidentified events are hidden. IP, AP-name and IP-derived MAC matches are unverified and can be stale.";
            if (readers.Length == 0)
                NetworkDeviceFilterStatus.Text += " Load Readers to include reader events.";
            if (AccessPointRows.Count == 0)
                NetworkDeviceFilterStatus.Text += " Add or load access points to include AP events.";
            NetworkDeviceFilterStatus.Visibility = Visibility.Visible;
        }
        else
            NetworkDeviceFilterStatus.Visibility = Visibility.Collapsed;
        _networkEventView?.Refresh();

        var coverage = _networkCoverageStart is null
            ? "No collection coverage."
            : $"Collection coverage from {_networkCoverageStart.Value:yyyy-MM-dd HH:mm:ss zzz}" +
              (_networkCoverageEnd is null ? " to now." : $" to {_networkCoverageEnd.Value:yyyy-MM-dd HH:mm:ss zzz}.");
        NetworkCollectionStatus.Text =
            $"{_networkListenerStatus} {coverage} Showing the last {hours} hours; " +
            $"{_networkEvents.Count} events retained for up to 24 hours; " +
            $"{_networkMalformed} malformed/unsupported messages; {_networkEvicted} evicted by the 10,000-event limit. " +
            "Events are observed, not guaranteed complete; restarting collection clears this history.";
    }
}
