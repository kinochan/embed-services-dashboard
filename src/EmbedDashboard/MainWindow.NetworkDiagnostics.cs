using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Security;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Threading;
using EmbedDashboard.Models;
using EmbedDashboard.Services;
using Microsoft.Win32;

namespace EmbedDashboard;

public partial class MainWindow
{
    private const int NetworkEventLimit = 10000;
    private readonly NetworkCollectionSettingsStore _networkCollectionSettingsStore;
    private readonly NetworkEventHistoryStore _networkEventHistoryStore;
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
    private bool _networkListenerError;
    private bool _networkSettingsLoaded;
    private bool _networkHistoryInitialized;
    private bool _networkHistoryAvailable;
    private bool _networkHistoryEnabled;
    private bool _networkHistoryDirty;
    private int _networkHistoryRevision;
    private int _networkPendingRevision;
    private UnifiLogEvent[] _networkSavedEvents = [];
    private readonly List<UnifiApLogEvent> _networkApEvents = [];
    private UnifiApLogEvent[] _networkSavedApEvents = [];
    private readonly List<UnifiManualSwipeResult> _networkManualSwipeResults = [];
    private UnifiManualSwipeResult[] _networkSavedManualSwipeResults = [];
    private Task<(UnifiLogEvent[] Events, UnifiApLogEvent[] ApEvents,
        UnifiManualSwipeResult[] ManualSwipeResults, Guid Version)>? _networkHistoryWrite;
    private FileStream? _networkHistoryLease;
    private Guid _networkHistoryVersion;

    private void InitializeNetworkDiagnostics()
    {
        _networkEventView = CollectionViewSource.GetDefaultView(_networkEvents);
        _networkEventView.Filter = item =>
        {
            if (item is not UnifiLogEvent logEvent || logEvent.EffectiveAt < _networkWindowStart)
                return false;
            if (NetworkListedDevicesOnly.IsChecked == true && !MatchesListedNetworkDevice(logEvent))
                return false;
            var filter = NetworkEventFilter.Text.Trim();
            return filter.Length == 0 ||
                   $"{logEvent.Name} {logEvent.ClientMac} {logEvent.AccessPoint} {logEvent.Signal} {logEvent.DisplayReason} {logEvent.Message}"
                       .Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                   logEvent.RawCef.Contains(filter, StringComparison.OrdinalIgnoreCase);
        };
        NetworkTimelineGrid.ItemsSource = _networkEventView;
        _networkTimer.Tick += (_, _) =>
        {
            UpdateNetworkDiagnostics();
            SaveNetworkHistoryInBackground();
        };
        _networkTimer.Start();
        InitializeNetworkHistory();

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
            NetworkSyslogTimezoneInput.Text = settings.SyslogTimezone;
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

    private static bool IsNetworkHistoryError(Exception exception) =>
        exception is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException or
            JsonException or ArgumentException or NotSupportedException;

    private void InitializeNetworkHistory()
    {
        try
        {
            _networkHistoryLease = _networkEventHistoryStore.Acquire();
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            NetworkSaveHistory.IsEnabled = false;
            NetworkClearHistoryButton.IsEnabled = false;
            NetworkHistoryStatus.Text = $"Could not access event history: {exception.Message} Close any other dashboard using it, then reopen.";
            _networkHistoryInitialized = true;
            UpdateNetworkDiagnostics();
            return;
        }
        try
        {
            var history = _networkEventHistoryStore.Load();
            _networkHistoryVersion = history.Version;
            var cutoff = DateTimeOffset.Now.AddHours(-24);
            var retained = history.Events.Where(item => item.EffectiveAt >= cutoff)
                .OrderByDescending(item => item.EffectiveAt).Take(NetworkEventLimit).ToArray();
            var apRetained = history.ApEvents.Where(item => item.EventAt >= cutoff)
                .OrderByDescending(item => item.EventAt).Take(NetworkEventLimit).ToArray();
            var manualRetained = history.ManualSwipeResults.Where(item => item.EventAt >= cutoff)
                .OrderByDescending(item => item.TestedAt).Take(NetworkEventLimit).ToArray();
            if (retained.Length != history.Events.Count || apRetained.Length != history.ApEvents.Count ||
                manualRetained.Length != history.ManualSwipeResults.Count)
                _networkHistoryVersion = _networkEventHistoryStore.Save(history.SaveHistory, retained, apRetained, manualRetained);
            _networkSavedEvents = retained;
            _networkSavedApEvents = apRetained;
            _networkSavedManualSwipeResults = manualRetained;
            _networkApEvents.AddRange(apRetained);
            _networkManualSwipeResults.AddRange(manualRetained);
            foreach (var item in retained)
                _networkEvents.Add(item);
            _networkHistoryEnabled = history.SaveHistory;
            NetworkSaveHistory.IsChecked = history.SaveHistory;
            _networkHistoryAvailable = true;
            NetworkHistoryStatus.Text = history.SaveHistory
                ? $"Event history saving is on; {retained.Length} saved events loaded."
                : $"Event history saving is off; {retained.Length} previously saved events loaded.";
            if (!history.SaveHistory)
                ReleaseNetworkHistoryLease();
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            ReleaseNetworkHistoryLease();
            NetworkSaveHistory.IsEnabled = false;
            NetworkHistoryStatus.Text = $"Could not load saved event history: {exception.Message} Clear history to reset it.";
        }
        finally
        {
            _networkHistoryInitialized = true;
        }
        UpdateNetworkDiagnostics();
    }

    private void ReleaseNetworkHistoryLease()
    {
        _networkHistoryLease?.Dispose();
        _networkHistoryLease = null;
    }

    private void AcquireNetworkHistoryLease(bool checkVersion)
    {
        if (_networkHistoryLease is not null)
            return;
        var lease = _networkEventHistoryStore.Acquire();
        try
        {
            if (checkVersion && _networkEventHistoryStore.Load().Version != _networkHistoryVersion)
                throw new InvalidDataException("Event history changed in another dashboard. Reopen this dashboard before saving.");
            _networkHistoryLease = lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private void MarkNetworkHistoryDirty()
    {
        _networkHistoryDirty = true;
        _networkHistoryRevision++;
    }

    private bool CompleteNetworkHistoryWrite()
    {
        var task = _networkHistoryWrite;
        if (task is null)
            return true;
        try
        {
            var result = task.GetAwaiter().GetResult();
            _networkSavedEvents = result.Events;
            _networkSavedApEvents = result.ApEvents;
            _networkSavedManualSwipeResults = result.ManualSwipeResults;
            _networkHistoryVersion = result.Version;
            if (_networkHistoryRevision == _networkPendingRevision)
                _networkHistoryDirty = false;
            NetworkHistoryStatus.Text = _networkHistoryEnabled
                ? "Event history saving is on."
                : "Event history saving is off; previously saved events are kept.";
            return true;
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            NetworkHistoryStatus.Text = $"Could not save event history: {exception.Message}";
            return false;
        }
        finally
        {
            _networkHistoryWrite = null;
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
        }
    }

    private async void SaveNetworkHistoryInBackground()
    {
        if (!_networkHistoryAvailable || !_networkHistoryDirty || _networkHistoryWrite is not null)
            return;
        try
        {
            AcquireNetworkHistoryLease(checkVersion: true);
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            NetworkHistoryStatus.Text = $"Could not save event history: {exception.Message}";
            return;
        }
        var snapshot = _networkHistoryEnabled ? _networkEvents.ToArray() : _networkSavedEvents;
        var apSnapshot = _networkHistoryEnabled ? _networkApEvents.ToArray() : _networkSavedApEvents;
        var manualSnapshot = _networkHistoryEnabled ? _networkManualSwipeResults.ToArray() : _networkSavedManualSwipeResults;
        var enabled = _networkHistoryEnabled;
        _networkPendingRevision = _networkHistoryRevision;
        var task = Task.Run(() =>
        {
            var version = _networkEventHistoryStore.Save(enabled, snapshot, apSnapshot, manualSnapshot);
            return (snapshot, apSnapshot, manualSnapshot, version);
        });
        _networkHistoryWrite = task;
        try
        {
            await task;
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            if (ReferenceEquals(_networkHistoryWrite, task))
                CompleteNetworkHistoryWrite();
            return;
        }
        if (ReferenceEquals(_networkHistoryWrite, task))
            CompleteNetworkHistoryWrite();
    }

    private void NetworkSaveHistory_Changed(object sender, RoutedEventArgs e)
    {
        if (!_networkHistoryInitialized || !_networkHistoryAvailable)
            return;
        CompleteNetworkHistoryWrite();
        var enabled = NetworkSaveHistory.IsChecked == true;
        try
        {
            AcquireNetworkHistoryLease(checkVersion: true);
            UpdateNetworkDiagnostics();
            var snapshot = _networkEvents.ToArray();
            var apSnapshot = _networkApEvents.ToArray();
            var manualSnapshot = _networkManualSwipeResults.ToArray();
            _networkHistoryVersion = _networkEventHistoryStore.Save(enabled, snapshot, apSnapshot, manualSnapshot);
            _networkSavedEvents = snapshot;
            _networkSavedApEvents = apSnapshot;
            _networkSavedManualSwipeResults = manualSnapshot;
            _networkHistoryEnabled = enabled;
            _networkHistoryDirty = false;
            _networkHistoryRevision++;
            NetworkHistoryStatus.Text = enabled
                ? "Event history saving is on; updates are saved approximately every 10 seconds."
                : "Event history saving is off; previously saved events are kept.";
            if (!enabled)
                ReleaseNetworkHistoryLease();
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
            _networkHistoryInitialized = false;
            NetworkSaveHistory.IsChecked = _networkHistoryEnabled;
            _networkHistoryInitialized = true;
            NetworkHistoryStatus.Text = $"Could not change event history saving: {exception.Message}";
        }
    }

    private bool FlushNetworkHistoryOnClose()
    {
        CompleteNetworkHistoryWrite();
        if (!_networkHistoryAvailable || !_networkHistoryDirty)
            return true;
        try
        {
            AcquireNetworkHistoryLease(checkVersion: true);
            _networkHistoryVersion = _networkEventHistoryStore.Save(_networkHistoryEnabled,
                _networkHistoryEnabled ? _networkEvents.ToArray() : _networkSavedEvents,
                _networkHistoryEnabled ? _networkApEvents.ToArray() : _networkSavedApEvents,
                _networkHistoryEnabled ? _networkManualSwipeResults.ToArray() : _networkSavedManualSwipeResults);
            _networkHistoryDirty = false;
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
            return true;
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
            NetworkHistoryStatus.Text = $"Could not save event history: {exception.Message}";
            return MessageBox.Show(this,
                $"Could not save the latest network event history: {exception.Message}\n\nClose anyway and lose unsaved changes?",
                "Network event history", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }
    }

    private void NetworkExport_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export visible UniFi events",
            Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = ".csv",
            FileName = $"UniFi_Events_{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            var events = NetworkTimelineGrid.Items.OfType<UnifiLogEvent>().ToArray();
            NetworkEventHistoryStore.Export(dialog.FileName, events);
            NetworkEventActionStatus.Text = $"Exported {events.Length} visible events to {dialog.FileName}.";
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            NetworkEventActionStatus.Text = $"Could not export events: {exception.Message}";
            MessageBox.Show(this, NetworkEventActionStatus.Text, "Export UniFi events", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void NetworkClear_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
                "Clear all retained and saved UniFi events, AP logs, and manual swipe results, including events hidden by filters? Collection will continue.",
                "Clear UniFi events", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            ClearNetworkHistory();
    }

    private void ClearNetworkHistory()
    {
        CompleteNetworkHistoryWrite();
        try
        {
            AcquireNetworkHistoryLease(checkVersion: false);
            _networkHistoryVersion = _networkEventHistoryStore.Save(_networkHistoryEnabled, []);
            _networkEvents.Clear();
            _networkApEvents.Clear();
            _networkManualSwipeResults.Clear();
            _apLogClearBefore = DateTimeOffset.Now;
            _networkSavedEvents = [];
            _networkSavedApEvents = [];
            _networkSavedManualSwipeResults = [];
            _networkHistoryAvailable = true;
            NetworkSaveHistory.IsEnabled = true;
            _networkHistoryDirty = false;
            _networkHistoryRevision++;
            _networkMalformed = _networkEvicted = 0;
            _networkCoverageStart = _networkCancellation is null ? null : DateTimeOffset.Now;
            _networkCoverageEnd = null;
            NetworkHistoryStatus.Text = _networkHistoryEnabled
                ? "Event history saving is on."
                : "Event history saving is off.";
            NetworkEventActionStatus.Text = "All retained and saved UniFi events, AP logs, and manual swipe results were cleared.";
            UpdateNetworkDiagnostics();
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
        }
        catch (Exception exception) when (IsNetworkHistoryError(exception))
        {
            if (!_networkHistoryEnabled)
                ReleaseNetworkHistoryLease();
            NetworkEventActionStatus.Text = $"Could not clear saved event history; retained events were not cleared: {exception.Message}";
            MessageBox.Show(this, NetworkEventActionStatus.Text, "Clear UniFi events", MessageBoxButton.OK, MessageBoxImage.Error);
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
        {
            var apIp = UnifiDiagnosticTimeline.ResolveAccessPointIp(logEvent,
                AccessPointRows.SelectMany(ap => new[] { (ap.Ip, ap.Name), (ap.Ip, ap.Unifi?.Name ?? "") }));
            new NetworkEventDetailsWindow(logEvent, _networkEvents, _networkApEvents, apIp,
                _networkManualSwipeResults, RecordManualSwipe)
                { Owner = this }.Show();
        }
    }

    private (bool Success, string Message) RecordManualSwipe(UnifiLogEvent logEvent)
    {
        var now = DateTimeOffset.Now;
        if (!_networkEvents.Contains(logEvent) || logEvent.EffectiveAt < now.AddHours(-24))
            return (false, "This event is no longer retained; the swipe was not recorded.");
        if (!UnifiRecoveryAssessment.CanRecordSwipe(logEvent, now))
            return (false, "A retained disconnect with a valid MAC, CEF record, and nonfuture time is required.");
        var intervening = UnifiRecoveryAssessment.HasInterveningDisconnect(logEvent, _networkEvents, _networkApEvents, now);
        var mac = UnifiEventParser.NormalizeMac(logEvent.ClientMac);
        _networkManualSwipeResults.RemoveAll(item => item.ClientMac == mac &&
            item.EventAt == logEvent.EffectiveAt && item.EventRawCef == logEvent.RawCef);
        _networkManualSwipeResults.Add(new UnifiManualSwipeResult(mac, logEvent.EffectiveAt, logEvent.RawCef, now));
        _networkManualSwipeResults.Sort((left, right) => right.TestedAt.CompareTo(left.TestedAt));
        if (_networkManualSwipeResults.Count > NetworkEventLimit)
            _networkManualSwipeResults.RemoveRange(NetworkEventLimit, _networkManualSwipeResults.Count - NetworkEventLimit);
        if (_networkHistoryEnabled)
            MarkNetworkHistoryDirty();
        UpdateNetworkDiagnostics();
        var status = _networkHistoryEnabled
            ? "Manual swipe recorded; it will be saved with event history."
            : "Manual swipe recorded for this session only; event-history saving is off.";
        return (true, intervening
            ? status + " Another disconnect occurred before the test, so recovery from this event is unverified."
            : status);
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
                AutoStart = NetworkAutoStart.IsChecked == true,
                SyslogTimezone = NetworkSyslogTimezoneInput.Text.Trim()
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
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(NetworkSyslogTimezoneInput.Text.Trim());
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            NetworkSettingsStatus.Text = $"Invalid syslog timezone: {exception.Message}";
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

        TimeZoneInfo syslogTimezone;
        try
        {
            syslogTimezone = TimeZoneInfo.FindSystemTimeZoneById(NetworkSyslogTimezoneInput.Text.Trim());
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            _networkListenerStatus = $"Invalid syslog timezone: {exception.Message}";
            _networkListenerError = true;
            UpdateNetworkDiagnostics();
            return;
        }

        if (!TryParseNetworkEndpoint(NetworkBindInput.Text, NetworkSenderInput.Text, NetworkPortInput.Text,
                out var bind, out var expectedSender, out var port))
        {
            _networkListenerStatus = "Enter a valid local bind IPv4, a unicast UniFi sender IPv4, and a UDP port from 1 to 65535.";
            _networkListenerError = true;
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
            _networkListenerError = true;
            UpdateNetworkDiagnostics();
            return;
        }

        if (saveSettings)
            SaveNetworkCollectionSettings(bind, expectedSender, port);

        var cancellation = new CancellationTokenSource();
        _networkCancellation = cancellation;
        _networkSocket = socket;
        _networkMalformed = 0;
        _networkEvicted = 0;
        _networkCoverageStart = DateTimeOffset.Now;
        _networkCoverageEnd = null;
        _networkListenerStatus = $"Listening on {bind}:{port} for {expectedSender}.";
        _networkListenerError = false;
        NetworkStartButton.IsEnabled = false;
        NetworkStopButton.IsEnabled = true;
        NetworkBindInput.IsEnabled = NetworkSenderInput.IsEnabled = NetworkPortInput.IsEnabled = NetworkSyslogTimezoneInput.IsEnabled = false;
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

                if (!UnifiEventParser.TryParse(text, DateTimeOffset.Now, out var logEvent, syslogTimezone) || logEvent is null)
                {
                    _networkMalformed++;
                    continue;
                }

                var insertAt = 0;
                while (insertAt < _networkEvents.Count && _networkEvents[insertAt].EffectiveAt > logEvent.EffectiveAt)
                    insertAt++;
                _networkEvents.Insert(insertAt, logEvent);
                if (_networkHistoryEnabled)
                    MarkNetworkHistoryDirty();
                if (_networkEvents.Count > NetworkEventLimit)
                {
                    var removed = _networkEvents[^1];
                    _networkEvents.RemoveAt(_networkEvents.Count - 1);
                    _networkEvicted++;
                    if (removed.ReceivedAt > _networkCoverageStart)
                        _networkCoverageStart = removed.ReceivedAt;
                }
                if (IsReaderDisconnect(logEvent) || IsReaderRoaming(logEvent) || IsApHealthEvent(logEvent))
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
            if (!cancellation.IsCancellationRequested)
            {
                _networkListenerStatus = $"Listener failed: {exception.Message}";
                _networkListenerError = true;
            }
        }
        finally
        {
            _networkCoverageEnd = DateTimeOffset.Now;
            if (cancellation.IsCancellationRequested)
            {
                _networkListenerStatus = "Collection stopped.";
                _networkListenerError = false;
            }
            socket.Dispose();
            cancellation.Dispose();
            _networkSocket = null;
            _networkCancellation = null;
            NetworkStartButton.IsEnabled = true;
            NetworkStopButton.IsEnabled = false;
            NetworkBindInput.IsEnabled = NetworkSenderInput.IsEnabled = NetworkPortInput.IsEnabled = NetworkSyslogTimezoneInput.IsEnabled = true;
            UpdateNetworkDiagnostics();
        }
    }

    private void NetworkStop_Click(object sender, RoutedEventArgs e)
    {
        StopNetworkDiagnostics();
        _networkListenerStatus = "Collection stopped.";
        _networkListenerError = false;
        UpdateNetworkDiagnostics();
    }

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

    private static bool IsReaderRoaming(UnifiLogEvent logEvent) =>
        logEvent.Name.Contains("roam", StringComparison.OrdinalIgnoreCase) &&
        (logEvent.HasClientIdentity || logEvent.ClientMac.Length > 0 || logEvent.ClientIp.Length > 0);

    private static bool IsApHealthEvent(UnifiLogEvent logEvent) =>
        !logEvent.HasClientIdentity && logEvent.ClientMac.Length == 0 && logEvent.ClientIp.Length == 0 &&
        (logEvent.Name.Contains("offline", StringComparison.OrdinalIgnoreCase) ||
         logEvent.Name.Contains("online", StringComparison.OrdinalIgnoreCase) ||
         logEvent.Name.Contains("disconnect", StringComparison.OrdinalIgnoreCase) ||
         logEvent.Name.Contains("connected", StringComparison.OrdinalIgnoreCase) ||
         logEvent.Name.Contains("uplink", StringComparison.OrdinalIgnoreCase));

    private Dictionary<ReaderRow, List<UnifiLogEvent>> GetRecentReaderEvents(
        DateTimeOffset now, ReaderRow[] readers, Func<UnifiLogEvent, bool> predicate)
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
        var matchesByReader = new Dictionary<ReaderRow, List<UnifiLogEvent>>();
        var cutoff = now.AddMinutes(-5);
        foreach (var logEvent in _networkEvents)
        {
            if (logEvent.EffectiveAt < cutoff || logEvent.EffectiveAt > now || !predicate(logEvent))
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
            if (!matchesByReader.TryGetValue(reader, out var readerEvents))
                matchesByReader.Add(reader, readerEvents = []);
            readerEvents.Add(logEvent);
        }
        return matchesByReader;
    }

    private void UpdateReaderDisconnectWarnings(DateTimeOffset now, ReaderRow[] readers)
    {
        var warnings = GetRecentReaderEvents(now, readers, IsReaderDisconnect)
            .Where(item => item.Value.Count > 3)
            .Select(item => (Reader: item.Key, Count: item.Value.Count,
                Latest: item.Value.MaxBy(logEvent => logEvent.EffectiveAt)!))
            .OrderByDescending(item => item.Latest.EffectiveAt)
            .Select(item =>
                $"Reader {item.Reader.ReaderId} ({item.Reader.Description}, {item.Reader.Ip}): " +
                $"{item.Count} disconnect events in 5 minutes; latest {item.Latest.EffectiveLocalAt:yyyy-MM-dd HH:mm:ss zzz} ({item.Latest.TimeSource}); " +
                $"AP: {(item.Latest.AccessPoint.Length > 0 ? item.Latest.AccessPoint : "not reported")}; " +
                $"reason: {(item.Latest.Reason.Length > 0 ? item.Latest.Reason : "not reported")}.")
            .ToArray();
        NetworkDisconnectWarnings.ItemsSource = warnings;
        NetworkDisconnectWarnings.Visibility = warnings.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NetworkDisconnectStatus.Text = readers.Length == 0
            ? "Disconnects: load Readers to analyze events."
            : warnings.Length == 0
                ? "Disconnects: no reader above 3 in 5 minutes."
                : "Repeated disconnects: more than 3 in 5 minutes:";
    }

    private void UpdateReaderRoamingWarnings(DateTimeOffset now, ReaderRow[] readers)
    {
        var warnings = GetRecentReaderEvents(now, readers, IsReaderRoaming)
            .Where(item => item.Value.Count > 3)
            .Select(item => (Reader: item.Key, Events: item.Value.OrderBy(logEvent => logEvent.EffectiveAt).ToArray()))
            .OrderByDescending(item => item.Events[^1].EffectiveAt)
            .Select(item =>
            {
                var latest = item.Events[^1];
                var accessPoints = item.Events.Select(logEvent => logEvent.AccessPoint)
                    .Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                return $"Reader {item.Reader.ReaderId} ({item.Reader.Description}, {item.Reader.Ip}): " +
                       $"{item.Events.Length} roaming-related events in 5 minutes; latest {latest.EffectiveLocalAt:yyyy-MM-dd HH:mm:ss zzz} ({latest.TimeSource}) " +
                       $"({latest.Name}); APs reported: {(accessPoints.Length > 0 ? string.Join(", ", accessPoints) : "not reported")}.";
            }).ToArray();
        NetworkRoamingWarnings.ItemsSource = warnings;
        NetworkRoamingWarnings.Visibility = warnings.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NetworkRoamingStatus.Text = readers.Length == 0
            ? "Roaming: load Readers to analyze events."
            : warnings.Length == 0
                ? "Roaming: no reader above 3 in 5 minutes."
                : "Repeated roaming: more than 3 in 5 minutes:";
    }

    private void UpdateApHealthEvents(DateTimeOffset now, int hours)
    {
        var byIp = AccessPointRows.Where(ap => PingMonitorService.IsCanonicalIpv4(ap.Ip.Trim()))
            .GroupBy(ap => ap.Ip.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);
        var byName = AccessPointRows
            .SelectMany(ap => new[] { (Name: ap.Name.Trim(), Ap: ap), (Name: ap.Unifi?.Name.Trim() ?? "", Ap: ap) })
            .Where(item => item.Name.Length > 0)
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.Key, AccessPoints: group.Select(item => item.Ap).Distinct().ToArray()))
            .Where(group => group.AccessPoints.Length == 1)
            .ToDictionary(group => group.Key, group => group.AccessPoints[0], StringComparer.OrdinalIgnoreCase);
        var matched = new List<(AccessPointRow Ap, UnifiLogEvent Event)>();
        foreach (var logEvent in _networkEvents)
        {
            if (logEvent.EffectiveAt < _networkWindowStart || logEvent.EffectiveAt > now || !IsApHealthEvent(logEvent))
                continue;
            AccessPointRow? ap;
            if (logEvent.DeviceIp.Length > 0)
                byIp.TryGetValue(logEvent.DeviceIp, out ap);
            else
                byName.TryGetValue(logEvent.DeviceName, out ap);
            if (ap is not null)
                matched.Add((ap, logEvent));
        }
        var recent = matched.OrderByDescending(item => item.Event.EffectiveAt).Take(10)
            .Select(item =>
                $"{item.Event.EffectiveLocalAt:yyyy-MM-dd HH:mm:ss zzz} ({item.Event.TimeSource}) - {item.Ap.Name} ({item.Ap.Ip}): {item.Event.Name}" +
                (item.Event.Reason.Length > 0 ? $"; reason: {item.Event.Reason}" : "") +
                (item.Event.Message.Length > 0 ? $"; {item.Event.Message}" : ""))
            .ToArray();
        NetworkApHealthEvents.ItemsSource = recent;
        NetworkApHealthEvents.Visibility = recent.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        NetworkApHealthStatus.Text = AccessPointRows.Count == 0
            ? "AP events: add or load access points."
            : matched.Count == 0
                ? $"AP events: none in the last {hours} hours."
                : $"AP events: showing {recent.Length} of {matched.Count} in {hours} hours:";
    }

    public sealed record ReaderRecoveryRow(string Reader, string Mac, string Recovery,
        string Association, string Authentication, string EmbedCommunication);

    private void NetworkRecoveryPanel_Expanded(object sender, RoutedEventArgs e) => UpdateNetworkDiagnostics();

    private void UpdateReaderRecovery(DateTimeOffset now, ReaderRow[] readers)
    {
        var macCounts = readers.Select(reader => UnifiEventParser.NormalizeMac(reader.UnifiMac))
            .Where(mac => mac.Length > 0).GroupBy(mac => mac)
            .ToDictionary(group => group.Key, group => group.Count());
        var cefByMac = _networkEvents.ToLookup(item => UnifiEventParser.NormalizeMac(item.ClientMac));
        var apByMac = _networkApEvents.ToLookup(item => UnifiEventParser.NormalizeMac(item.ClientMac));
        var manualByMac = _networkManualSwipeResults.ToLookup(item => item.ClientMac);
        var rows = new List<ReaderRecoveryRow>();
        foreach (var reader in readers)
        {
            var mac = UnifiEventParser.NormalizeMac(reader.UnifiMac);
            var name = string.IsNullOrWhiteSpace(reader.Description) ? reader.ReaderId : reader.Description;
            if (mac.Length == 0 || macCounts[mac] != 1)
            {
                rows.Add(new(name, mac, "Recovery unverified", "Reader MAC missing or ambiguous",
                    "Not available", "Not available"));
                continue;
            }
            var clientEvents = cefByMac[mac].ToArray();
            var selected = clientEvents.Where(item => IsReaderDisconnect(item) && item.EffectiveAt <= now)
                .MaxBy(item => item.EffectiveAt);
            if (selected is null)
            {
                rows.Add(new(name, mac, "Recovery unverified", "No retained disconnect event",
                    "Not available", "No manual swipe recorded"));
                continue;
            }
            var recovery = UnifiRecoveryAssessment.Evaluate(selected, clientEvents, apByMac[mac], manualByMac[mac], now);
            rows.Add(new(name, mac, recovery.Recovery, recovery.Association,
                recovery.Authentication, recovery.EmbedCommunication));
        }
        NetworkRecoveryGrid.ItemsSource = rows;
        NetworkRecoveryStatus.Text = readers.Length == 0
            ? "Load Readers to see recovery information."
            : "Latest retained disconnect per reader; MAC matches are unverified. These are not live connection checks.";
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
        while (_networkEvents.Count > 0 && _networkEvents[^1].EffectiveAt < retentionCutoff)
        {
            _networkEvents.RemoveAt(_networkEvents.Count - 1);
            if (_networkHistoryEnabled)
                MarkNetworkHistoryDirty();
        }
        if (!_networkHistoryEnabled && _networkSavedEvents.Any(item => item.EffectiveAt < retentionCutoff))
        {
            _networkSavedEvents = _networkSavedEvents.Where(item => item.EffectiveAt >= retentionCutoff).ToArray();
            MarkNetworkHistoryDirty();
        }
        if (_networkApEvents.RemoveAll(item => item.EventAt < retentionCutoff) > 0 && _networkHistoryEnabled)
            MarkNetworkHistoryDirty();
        if (!_networkHistoryEnabled && _networkSavedApEvents.Any(item => item.EventAt < retentionCutoff))
        {
            _networkSavedApEvents = _networkSavedApEvents.Where(item => item.EventAt >= retentionCutoff).ToArray();
            MarkNetworkHistoryDirty();
        }
        if (_networkManualSwipeResults.RemoveAll(item => item.EventAt < retentionCutoff) > 0 && _networkHistoryEnabled)
            MarkNetworkHistoryDirty();
        if (!_networkHistoryEnabled && _networkSavedManualSwipeResults.Any(item => item.EventAt < retentionCutoff))
        {
            _networkSavedManualSwipeResults = _networkSavedManualSwipeResults.Where(item => item.EventAt >= retentionCutoff).ToArray();
            MarkNetworkHistoryDirty();
        }
        var readers = ReaderRows.Where(row => !string.IsNullOrWhiteSpace(row.ReaderId)).ToArray();
        UpdateReaderDisconnectWarnings(now, readers);
        UpdateReaderRoamingWarnings(now, readers);
        UpdateApHealthEvents(now, hours);
        if (NetworkRecoveryPanel.IsExpanded)
            UpdateReaderRecovery(now, readers);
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
                $"Listed-device filter: {readers.Length} readers, {AccessPointRows.Count} APs. Unmatched events are hidden.";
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
            ? "No current collection coverage."
            : $"Current collection coverage from {_networkCoverageStart.Value:yyyy-MM-dd HH:mm:ss zzz}" +
              (_networkCoverageEnd is null ? " to now." : $" to {_networkCoverageEnd.Value:yyyy-MM-dd HH:mm:ss zzz}.");
        var details =
            $"{_networkListenerStatus} {coverage} Showing the last {hours} hours; " +
            $"{_networkEvents.Count} events retained for up to 24 hours; " +
            $"{_networkMalformed} malformed/unsupported messages; {_networkEvicted} evicted by the 10,000-event limit. " +
            "A listening socket does not guarantee packets are arriving. Events are not guaranteed complete; retained history may contain collection gaps.";
        var listening = _networkCancellation is { IsCancellationRequested: false };
        NetworkCollectionLight.SetResourceReference(Shape.FillProperty, listening ? "RunningColor" : "StoppedColor");
        NetworkCollectionState.Text = listening ? "Listening" : "Stopped";
        NetworkCollectionDetails.Text = details;
        AutomationProperties.SetName(NetworkCollectionIndicator, $"Log collection: {NetworkCollectionState.Text}");
        AutomationProperties.SetHelpText(NetworkCollectionIndicator, details);
        NetworkCollectionStatus.Text = _networkListenerStatus;
        NetworkCollectionStatus.Visibility = _networkListenerError ? Visibility.Visible : Visibility.Collapsed;
    }
}
