using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using EmbedDashboard.Models;
using EmbedDashboard.Services;
using Microsoft.Win32;

namespace EmbedDashboard;

public partial class MainWindow : Window
{
    private readonly WindowsServiceManager _serviceManager = new();
    private readonly ServiceMonitoringSettingsStore _serviceMonitoringStore;
    private readonly WindowsEventLogReader _eventLogReader = new();
    private readonly SqlDashboardService _sqlDashboardService = new();
    private readonly SqlTabSettingsStore _sqlSettingsStore = new();
    private readonly ReaderDashboardService _readerDashboardService = new();
    private readonly ReaderNetworkSettingsStore _readerNetworkSettingsStore = new();
    private readonly PingMonitorService _pingMonitor = new();
    private readonly UnifiNetworkClient _unifiNetworkClient = new();
    private readonly UnifiCertificateProbe _unifiCertificateProbe = new();
    private readonly ThemePreferenceStore _themePreferences = new();
    private readonly HistoryStore _historyStore = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        "ECS7",
        "Dashboard",
        "History"));
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _systemThemeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _accessPointTimer = new();
    private readonly Dictionary<string, string> _previousStatuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ReaderRow> _readerRowRefreshes = [];
    private HashSet<string> _disabledServiceMonitoring = new(StringComparer.OrdinalIgnoreCase);
    private string? _serviceMonitoringLoadError;
    private ICollectionView? _serviceView;
    private ICollectionView? _eventView;
    private ICollectionView? _readerView;
    private bool _isWorking;
    private bool _eventsLoaded;
    private bool _isInitialized;
    private bool _sqlBusy;
    private bool _readersLoaded;
    private bool _readerLoadBusy;
    private bool _accessPointPingBusy;
    private bool _supportSnapshotBusy;
    private bool _accessPointRangeScanned;
    private bool _unifiCheckBusy;
    private bool _accessPointUnifiBusy;
    private DashboardTheme _themeMode = DashboardTheme.Dark;
    private DashboardTheme _effectiveTheme = DashboardTheme.Dark;
    private DateTime? _lastScan;
    private DateTime? _lastSqlRefresh;
    private SqlTabSettings _sqlSettings = new();
    private SqlDashboardInfo? _sqlInfo;
    private ReaderNetworkSettings _readerNetworkSettings = new();
    private string? _readerSettingsLoadError;
    private string _readerDatabaseName = string.Empty;
    private string _readerServerName = string.Empty;
    private int _readerGeneration;

    public ObservableCollection<ServiceRow> Services { get; } =
        new(ServiceCatalog.All.Select(definition => new ServiceRow(definition)));

    public ObservableCollection<ReaderRow> ReaderRows { get; } = [];
    public ObservableCollection<AccessPointRow> AccessPointRows { get; } = [];
    public ObservableCollection<HistoryEntry> HistoryEntries { get; } = [];
    public ObservableCollection<WindowsEventEntry> WindowsEvents { get; } = [];
    public ObservableCollection<GroupHealthSummary> GroupSummaries { get; } = [];
    public ObservableCollection<SqlBackupRow> SqlBackupRows { get; } = [];
    public ObservableCollection<SqlFileInfo> SqlFiles { get; } = [];

public string DashboardTitle { get; } =
    $"EMBED Dashboard - v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";

    public MainWindow() : this(new ServiceMonitoringSettingsStore())
    {
    }

    public MainWindow(ServiceMonitoringSettingsStore serviceMonitoringStore)
        : this(serviceMonitoringStore, new NetworkCollectionSettingsStore(), new NetworkEventHistoryStore())
    {
    }

    internal MainWindow(ServiceMonitoringSettingsStore serviceMonitoringStore,
        NetworkCollectionSettingsStore networkCollectionSettingsStore,
        NetworkEventHistoryStore networkEventHistoryStore)
    {
        _serviceMonitoringStore = serviceMonitoringStore;
        _networkCollectionSettingsStore = networkCollectionSettingsStore;
        _networkEventHistoryStore = networkEventHistoryStore;
        InitializeComponent();
        DataContext = this;
        _serviceView = CollectionViewSource.GetDefaultView(Services);
        _eventView = CollectionViewSource.GetDefaultView(WindowsEvents);
        _readerView = CollectionViewSource.GetDefaultView(ReaderRows);
        ServiceGrid.ItemsSource = _serviceView;
        EventsGrid.ItemsSource = _eventView;
        ReadersGrid.ItemsSource = _readerView;
        AccessPointsGrid.ItemsSource = AccessPointRows;
        _eventView.Filter = IsEventVisible;
        _readerView.Filter = IsReaderVisible;
        UpdateReaderVisibleCount();
        try
        {
            _disabledServiceMonitoring = _serviceMonitoringStore.Load();
            foreach (var row in Services)
            {
                row.IsMonitoring = !_disabledServiceMonitoring.Contains(row.Name);
            }
        }
        catch (Exception exception)
        {
            _serviceMonitoringLoadError = exception.Message;
        }

        try
        {
            _sqlSettings = _sqlSettingsStore.Load();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not load SQL settings: {exception.Message}";
        }

        SqlServerInput.Text = _sqlSettings.Server;
        LoadSqlMaintenanceSettings();
        try
        {
            _readerNetworkSettings = _readerNetworkSettingsStore.Load();
            if (_readerNetworkSettings.PingSeconds is < 15 or > 3600)
            {
                throw new InvalidDataException("Saved access point ping interval must be from 15 to 3,600 seconds.");
            }

            foreach (var savedAp in _readerNetworkSettings.KnownAccessPoints)
            {
                if (!PingMonitorService.IsCanonicalIpv4(savedAp.Ip))
                {
                    throw new InvalidDataException($"Saved access point address '{savedAp.Ip}' is not a canonical IPv4 address.");
                }

                if (!AccessPointRows.Any(row => row.Ip == savedAp.Ip))
                {
                    AccessPointRows.Add(new AccessPointRow(
                        savedAp.Ip, savedAp.Name, savedAp.LastSeen, isManuallyAdded: savedAp.IsManuallyAdded));
                }
            }
        }
        catch (Exception exception)
        {
            _readerSettingsLoadError = exception.Message;
            _readerNetworkSettings = new ReaderNetworkSettings();
            AccessPointRows.Clear();
        }

        AccessPointRangeStart.Text = _readerNetworkSettings.RangeStart;
        AccessPointRangeEnd.Text = _readerNetworkSettings.RangeEnd;
        AccessPointPingSeconds.Text = _readerNetworkSettings.PingSeconds.ToString(CultureInfo.InvariantCulture);
        AccessPointUnifiAddress.Text = _readerNetworkSettings.UnifiAddress;
        UnifiOriginInput.Text = string.IsNullOrWhiteSpace(_readerNetworkSettings.CertificateOrigin)
            ? "https://"
            : _readerNetworkSettings.CertificateOrigin;
        UnifiFingerprintInput.Text = _readerNetworkSettings.CertificateSha256;
        UnifiKeyStatusText.Text = _readerSettingsLoadError is not null
            ? $"Could not load network settings: {_readerSettingsLoadError}"
            : _readerNetworkSettings.NeedsApiKeyReentry
                ? "Legacy API key found; enter it again to migrate to C# DPAPI storage."
                : string.IsNullOrEmpty(_readerNetworkSettings.EncryptedApiKey)
                    ? "No API key saved."
                    : "A DPAPI-protected API key is saved for this Windows user.";
        UpdateAccessPointCounts();
        try
        {
            _themeMode = _themePreferences.Load();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not load saved theme: {exception.Message}";
        }

        ThemeSelector.SelectedIndex = (int)_themeMode;
        ApplyTheme();
        InitializeDevices();
        InitializeServerLogs();
        InitializeNetworkDiagnostics();
        _isInitialized = true;
        _refreshTimer.Tick += async (_, _) => await RefreshServicesAsync();
        _systemThemeTimer.Tick += (_, _) => RefreshSystemTheme();
        _accessPointTimer.Tick += async (_, _) => await PingKnownAccessPointsAsync();
        Loaded += async (_, _) =>
        {
            if (_serviceMonitoringLoadError is not null)
            {
                MessageBox.Show(this,
                    $"Could not load service monitoring settings. All services are being monitored; monitoring changes are disabled until the settings can be loaded.\n\n{_serviceMonitoringLoadError}",
                    "Service monitoring settings", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            try
            {
                foreach (var entry in _historyStore.Load())
                {
                    HistoryEntries.Add(entry);
                }
            }
            catch (Exception exception)
            {
                StatusText.Text = $"Could not load saved history: {exception.Message}";
            }

            UpdateHistoryCount();
            await RefreshServicesAsync();
            _refreshTimer.Start();
            _systemThemeTimer.Start();
            StartDeviceMonitoring();
        };
        Closing += (_, e) =>
        {
            if (_supportSnapshotBusy)
            {
                e.Cancel = true;
                StatusText.Text = "Wait for the support snapshot to finish before closing.";
                return;
            }

            if (!FlushNetworkHistoryOnClose())
            {
                e.Cancel = true;
                return;
            }

            ReleaseNetworkHistoryLease();
            _refreshTimer.Stop();
            _systemThemeTimer.Stop();
            _accessPointTimer.Stop();
            _deviceTimer.Stop();
            _networkTimer.Stop();
            StopNetworkDiagnostics();
            StopApLogCollection();
        };
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshServicesAsync();

    private async void StartAll_Click(object sender, RoutedEventArgs e) =>
        await RunBulkActionAsync(ServiceAction.Start);

    private async void StopAll_Click(object sender, RoutedEventArgs e) =>
        await RunBulkActionAsync(ServiceAction.Stop);

    private async void RestartAll_Click(object sender, RoutedEventArgs e) =>
        await RunBulkActionAsync(ServiceAction.Restart);

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ServiceRow row })
        {
            await RunServiceActionAsync(row, ServiceAction.Start);
        }
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ServiceRow row })
        {
            await RunServiceActionAsync(row, ServiceAction.Stop);
        }
    }

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ServiceRow row })
        {
            await RunServiceActionAsync(row, ServiceAction.Restart);
        }
    }

    private async void Monitoring_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: ServiceRow row } checkBox)
        {
            return;
        }

        var enabled = checkBox.IsChecked == true;
        if (_serviceMonitoringLoadError is not null)
        {
            checkBox.SetCurrentValue(CheckBox.IsCheckedProperty, row.IsMonitoring);
            StatusText.Text = $"Cannot change monitoring settings: {_serviceMonitoringLoadError}";
            return;
        }

        var disabledNames = new HashSet<string>(_disabledServiceMonitoring, StringComparer.OrdinalIgnoreCase);
        if (enabled)
        {
            disabledNames.Remove(row.Name);
        }
        else
        {
            disabledNames.Add(row.Name);
        }

        try
        {
            _serviceMonitoringStore.Save(disabledNames);
        }
        catch (Exception exception)
        {
            checkBox.SetCurrentValue(CheckBox.IsCheckedProperty, row.IsMonitoring);
            StatusText.Text = $"Could not save service monitoring settings: {exception.Message}";
            return;
        }

        _disabledServiceMonitoring = disabledNames;
        row.IsMonitoring = enabled;
        _previousStatuses.Remove(row.Name);
        UpdateSummary();
        StatusText.Text = $"{row.DisplayName}: monitoring {(enabled ? "enabled" : "off")}.";
        if (enabled && !_isWorking)
        {
            await RefreshServicesAsync();
        }
    }

    private void GroupFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_serviceView is null || GroupFilter.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        var selectedGroup = item.Content?.ToString();
        _serviceView.Filter = selectedGroup is null or "All"
            ? null
            : value => value is ServiceRow row && row.Group == selectedGroup;
    }

    private void ThemeSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || ThemeSelector.SelectedIndex < 0)
        {
            return;
        }

        _themeMode = (DashboardTheme)ThemeSelector.SelectedIndex;
        ApplyTheme();
        try
        {
            _themePreferences.Save(_themeMode);
            StatusText.Text = $"{_themeMode} theme applied.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Theme applied but could not be saved: {exception.Message}";
        }
    }

    private void RefreshSystemTheme()
    {
        if (_themeMode != DashboardTheme.System)
        {
            return;
        }

        var currentTheme = ThemeManager.GetEffectiveTheme(_themeMode);
        if (currentTheme != _effectiveTheme)
        {
            ApplyTheme();
        }
    }

    private void ApplyTheme()
    {
        _effectiveTheme = ThemeManager.GetEffectiveTheme(_themeMode);
        ThemeManager.Apply(Application.Current, _themeMode);
    }

    private async void DashboardTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != DashboardTabs || DashboardTabs.SelectedItem is not TabItem selectedTab)
        {
            return;
        }

        if (selectedTab.Tag as string == "Readers" && !_readersLoaded)
        {
            await RefreshReadersAsync();
        }
        else if (selectedTab.Tag as string == "ServerLogs" && !_logsLoaded && !_logsBusy)
        {
            await ScanServerLogsAsync();
        }
        else if (selectedTab.Tag as string == "Events" && !_eventsLoaded)
        {
            await RefreshEventsAsync();
        }
        else if (selectedTab.Tag as string == "Sql" &&
                 (_lastSqlRefresh is null || DateTime.Now - _lastSqlRefresh > TimeSpan.FromMinutes(1)))
        {
            await RefreshSqlAsync();
        }
    }

    private async void ReaderSections_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != ReaderSections ||
            ReaderSections.SelectedItem is not TabItem { Header: "Access Points" })
        {
            return;
        }

        if (!_accessPointRangeScanned)
        {
            await RescanAccessPointsAsync();
        }

        _accessPointTimer.Interval = TimeSpan.FromSeconds(_readerNetworkSettings.PingSeconds);
        _accessPointTimer.Start();
    }

    private async void RefreshReaders_Click(object sender, RoutedEventArgs e) =>
        await RefreshReadersAsync();

    private void CopyReaders_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var lines = new List<string>
            {
                $"Database: {_readerDatabaseName} on {SqlServerInput.Text.Trim()}",
                $"Swiper units: {ReadersSwiperCount.Text} ({ReadersSwiperNote.Text})   Reader units: {ReadersUnitCount.Text}   " +
                $"STS: {ReadersStsCount.Text}   STP: {ReadersStpCount.Text}   Paused: {ReadersPausedCount.Text}   " +
                $"Offline readers: {ReadersOfflineCount.Text} ({ReadersOnlineNote.Text})",
                "",
                string.Join('\t', new[]
                {
                    "Type", "Description", "Game Id", "Reader Id", "IP", "Paused", "Online",
                    "Last comms", "UniFi match", "UniFi AP", "UniFi MAC", "AP uptime", "AP radio TX retries"
                })
            };
            lines.AddRange(_readerView?.Cast<ReaderRow>().Select(row => string.Join('\t', new[]
            {
                row.Type, row.Description, row.GameId, row.ReaderId, row.Ip, row.Paused, row.Online,
                row.LastComms, row.UnifiStatus, row.UnifiAp, row.UnifiMac, row.UnifiApUptime, row.UnifiApRetries
            })) ?? []);
            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            ReadersStatusText.Text = "Reader counts and the visible list copied to the clipboard.";
        }
        catch (Exception exception)
        {
            ReadersStatusText.Text = $"Could not copy reader data: {exception.Message}";
        }
    }

    private void ReaderRow_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow { Item: ReaderRow reader })
        {
            ShowReaderDetails(reader);
        }
    }

    private void ReadersGrid_LoadingRow(object sender, DataGridRowEventArgs e)
    {
        var contextMenu = new ContextMenu();
        contextMenu.Items.Add(CreateMenuItem("Ping", PingReader_Click));
        contextMenu.Items.Add(CreateMenuItem("Ping and SQL Check", PingAndSqlRefreshReader_Click));
        contextMenu.Items.Add(CreateMenuItem("Ping and UniFi Check", PingAndUnifiCheckReader_Click));
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(CreateMenuItem("Full Refresh", RefreshReaders_Click));
        contextMenu.Items.Add(new Separator());
        contextMenu.Items.Add(CreateMenuItem("Details", ReaderDetailsMenu_Click));
        e.Row.ContextMenu = contextMenu;

        MenuItem CreateMenuItem(string header, RoutedEventHandler handler)
        {
            var item = new MenuItem { Header = header, Tag = e.Row };
            item.Click += handler;
            return item;
        }
    }

    private async void PingReader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: DataGridRow { Item: ReaderRow reader } })
        {
            await RefreshReaderPingAsync(reader);
        }
    }

    private async void PingAndSqlRefreshReader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: DataGridRow { Item: ReaderRow reader } })
        {
            await RefreshReaderAndPingAsync(reader);
        }
    }

    private async void PingAndUnifiCheckReader_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: DataGridRow { Item: ReaderRow reader } })
        {
            await PingAndCheckReaderUnifiAsync(reader);
        }
    }

    private void ReaderDetailsMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: DataGridRow { Item: ReaderRow reader } })
        {
            ShowReaderDetails(reader);
        }
    }

    private void ShowReaderDetails(ReaderRow reader)
    {
        var reportedNetwork = UnifiEventParser.FindLastReportedNetwork(
            reader.UnifiMac, ReaderRows.Select(row => row.UnifiMac), _networkEvents);
        new ReaderDetailsWindow(reader, _readerDatabaseName, reportedNetwork) { Owner = this }.Show();
    }

    private async Task PingAndCheckReaderUnifiAsync(ReaderRow reader)
    {
        if (_readerLoadBusy || !ReaderRows.Contains(reader))
        {
            ReadersStatusText.Text = "Wait for the reader list refresh to complete before checking a reader.";
            return;
        }

        await RefreshReaderPingAsync(reader);
        if (_readerLoadBusy || !ReaderRows.Contains(reader))
        {
            return;
        }

        await CheckReaderUnifiAsync(reader);
    }

    private async Task CheckReaderUnifiAsync(ReaderRow reader)
    {
        var label = string.IsNullOrWhiteSpace(reader.Description) ? reader.Ip : reader.Description;
        if (_readerLoadBusy || !ReaderRows.Contains(reader))
        {
            ReadersStatusText.Text = "Wait for the reader list refresh to complete before checking a reader.";
            return;
        }

        if (string.IsNullOrWhiteSpace(reader.ReaderId))
        {
            ClearReaderUnifiDetails(reader, "No reader unit");
            UnifiStatusText.Text = $"{label} has no reader unit to check with UniFi.";
            ReadersStatusText.Text = $"{label} has no reader unit to check with UniFi.";
            return;
        }

        var ip = reader.Ip.Trim();
        if (!PingMonitorService.IsCanonicalIpv4(ip))
        {
            ClearReaderUnifiDetails(reader, "Invalid reader IP");
            UnifiStatusText.Text = $"Cannot check UniFi for {label}: no valid IPv4 address is available.";
            ReadersStatusText.Text = $"Cannot check UniFi for {label}: no valid IPv4 address is available.";
            return;
        }

        var duplicateIpCount = ReaderRows.Count(candidate =>
            !string.IsNullOrWhiteSpace(candidate.ReaderId) &&
            PingMonitorService.IsCanonicalIpv4(candidate.Ip.Trim()) &&
            string.Equals(candidate.Ip.Trim(), ip, StringComparison.OrdinalIgnoreCase));
        if (duplicateIpCount > 1)
        {
            ClearReaderUnifiDetails(reader, "Duplicate reader IP");
            UnifiStatusText.Text = $"Cannot check UniFi for {label}: {ip} is assigned to multiple readers.";
            ReadersStatusText.Text = $"Cannot check UniFi for {label}: {ip} is assigned to multiple readers.";
            return;
        }

        if (_unifiCheckBusy)
        {
            ReadersStatusText.Text = "A UniFi check is already running.";
            return;
        }

        if (!_readerRowRefreshes.Add(reader))
        {
            ReadersStatusText.Text = $"A refresh is already running for {label}.";
            return;
        }

        try
        {
            if (!TryGetUnifiConnection(out var connection, out var error))
            {
                UnifiStatusText.Text = error;
                ReadersStatusText.Text = $"Ping status for {label}: {reader.Online}. {error}";
                return;
            }

            var generation = _readerGeneration;
            var networkScope = GetReaderUnifiScope();
            var originText = UnifiOriginInput.Text;
            var siteText = UnifiSiteInput.Text;
            var fingerprintText = UnifiFingerprintInput.Text;
            var skipVerification = SkipUnifiCertificateValidation.IsChecked;
            var encryptedKey = _readerNetworkSettings.EncryptedApiKey;
            _unifiCheckBusy = true;
            CheckUnifiButton.IsEnabled = false;
            ClearReaderUnifiDetails(reader, string.Empty);
            UnifiStatusText.Text = $"Checking {label} ({ip}) with UniFi...";

            try
            {
                var result = await _unifiNetworkClient.CheckClientsAsync(
                    connection.Origin,
                    connection.ApiKey,
                    connection.Site,
                    [ip],
                    connection.Fingerprint,
                    connection.SkipCertificateValidation);
                if (generation != _readerGeneration ||
                    networkScope != GetReaderUnifiScope() ||
                    originText != UnifiOriginInput.Text ||
                    siteText != UnifiSiteInput.Text ||
                    fingerprintText != UnifiFingerprintInput.Text ||
                    skipVerification != SkipUnifiCertificateValidation.IsChecked ||
                    encryptedKey != _readerNetworkSettings.EncryptedApiKey ||
                    !ReaderRows.Contains(reader) ||
                    !string.Equals(reader.Ip.Trim(), ip, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Reader, UniFi, or SQL settings changed during the check. Results were discarded.");
                }

                var match = result.Results.SingleOrDefault(item =>
                    string.Equals(item.Ip, ip, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("UniFi returned no result for this reader.");
                ApplyReaderUnifiMatch(reader, match);
                var certificateNote = connection.SkipCertificateValidation
                    ? " Certificate unverified."
                    : string.Empty;
                var healthNote = string.IsNullOrWhiteSpace(match.HealthError)
                    ? string.Empty
                    : $" AP health error: {match.HealthError}";
                UnifiStatusText.Text =
                    $"Checked {label} at {DateTime.Now:HH:mm:ss}; site {result.SiteId}.{certificateNote}" +
                    $" IP matches are unverified; not found does not mean offline.{healthNote}";
                ReadersStatusText.Text = $"Ping status for {label}: {reader.Online}. UniFi: {match.Status}.";
            }
            catch (Exception exception)
            {
                if (ReaderRows.Contains(reader))
                {
                    ClearReaderUnifiDetails(reader, "Check failed");
                }

                UnifiStatusText.Text =
                    $"UniFi check for {label} failed: {exception.Message} Check the local URL, API key and certificate.";
                ReadersStatusText.Text = $"Ping status for {label}: {reader.Online}. UniFi check failed: {exception.Message}";
            }
            finally
            {
                _unifiCheckBusy = false;
                CheckUnifiButton.IsEnabled = true;
            }
        }
        finally
        {
            _readerRowRefreshes.Remove(reader);
        }
    }

    private static void ClearReaderUnifiDetails(ReaderRow reader, string status)
    {
        reader.UnifiStatus = status;
        reader.UnifiAp = string.Empty;
        reader.UnifiMac = string.Empty;
        reader.UnifiApUptime = string.Empty;
        reader.UnifiApRetries = string.Empty;
        reader.UnifiApFirmware = string.Empty;
        reader.UnifiApChannel = string.Empty;
        reader.UnifiApErrors = string.Empty;
        reader.UnifiNetworkName = string.Empty;
    }

    private static void ApplyReaderUnifiMatch(ReaderRow reader, UnifiClientMatch match)
    {
        reader.UnifiStatus = match.Status;
        reader.UnifiAp = match.AccessPoint;
        reader.UnifiMac = match.MacAddress;
        reader.UnifiApUptime = match.AccessPointUptime;
        reader.UnifiApRetries = match.RadioRetries;
        reader.UnifiApFirmware = match.AccessPointFirmware;
        reader.UnifiApChannel = match.AccessPointChannels;
    }

    private async Task RefreshReaderAndPingAsync(ReaderRow reader)
    {
        var label = string.IsNullOrWhiteSpace(reader.Description) ? reader.Ip : reader.Description;
        if (_readerLoadBusy)
        {
            ReadersStatusText.Text = "Wait for the full reader refresh to complete before refreshing a reader.";
            return;
        }

        if (!ReaderRows.Contains(reader))
        {
            ReadersStatusText.Text = "This reader is no longer in the list. Use Full Refresh.";
            return;
        }

        var server = SqlServerInput.Text.Trim();
        if (!string.Equals(server, _readerServerName, StringComparison.OrdinalIgnoreCase))
        {
            ReadersStatusText.Text = "The SQL Server changed. Use Full Refresh before refreshing this reader.";
            return;
        }

        if (string.IsNullOrWhiteSpace(reader.SwiperId))
        {
            ReadersStatusText.Text = $"Cannot identify the SQL record for {label}. Use Full Refresh.";
            return;
        }

        if (!_readerRowRefreshes.Add(reader))
        {
            ReadersStatusText.Text = $"A refresh is already running for {label}.";
            return;
        }

        var generation = _readerGeneration;
        var database = _readerDatabaseName;
        ReadersStatusText.Text = $"Refreshing {label} from SQL...";
        try
        {
            var result = await Task.Run(() =>
                _readerDashboardService.ReadReader(server, database, reader.SwiperId, reader.LocationId));
            if (_readerLoadBusy || generation != _readerGeneration ||
                !string.Equals(SqlServerInput.Text.Trim(), server, StringComparison.OrdinalIgnoreCase) ||
                !ReaderRows.Contains(reader))
            {
                ReadersStatusText.Text = $"The reader list or SQL Server changed while refreshing {label}; the result was discarded.";
                return;
            }

            if (result.Row is not { } refreshedReader)
            {
                ReadersStatusText.Text =
                    $"{label} was not found in SQL database {result.Database}. Use Full Refresh to reload the list.";
                return;
            }

            var index = ReaderRows.IndexOf(reader);
            if (string.Equals(reader.ReaderId, refreshedReader.ReaderId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(reader.Ip, refreshedReader.Ip, StringComparison.OrdinalIgnoreCase))
            {
                refreshedReader.Online = reader.Online;
                refreshedReader.UnifiStatus = reader.UnifiStatus;
                refreshedReader.UnifiAp = reader.UnifiAp;
                refreshedReader.UnifiMac = reader.UnifiMac;
                refreshedReader.UnifiApUptime = reader.UnifiApUptime;
                refreshedReader.UnifiApRetries = reader.UnifiApRetries;
                refreshedReader.UnifiApFirmware = reader.UnifiApFirmware;
                refreshedReader.UnifiApChannel = reader.UnifiApChannel;
                refreshedReader.UnifiApErrors = reader.UnifiApErrors;
                refreshedReader.UnifiNetworkName = reader.UnifiNetworkName;
            }

            _readerDatabaseName = result.Database;
            ReaderRows[index] = refreshedReader;
            _readerView?.Refresh();
            UpdateReaderVisibleCount();
            UpdateReaderOnlineNote();
            _readerRowRefreshes.Remove(reader);
            await RefreshReaderPingAsync(refreshedReader);
        }
        catch (Exception exception)
        {
            ReadersStatusText.Text = $"Could not refresh {label} from SQL: {exception.Message}";
        }
        finally
        {
            _readerRowRefreshes.Remove(reader);
        }
    }

    private async Task RefreshReaderPingAsync(ReaderRow reader)
    {
        var label = string.IsNullOrWhiteSpace(reader.Description) ? reader.Ip : reader.Description;
        if (_readerLoadBusy)
        {
            ReadersStatusText.Text = "Wait for the reader list refresh to complete before refreshing a reader.";
            return;
        }

        if (!ReaderRows.Contains(reader))
        {
            ReadersStatusText.Text = "This reader is no longer in the list. Refresh the reader list.";
            return;
        }

        if (!_readerRowRefreshes.Add(reader))
        {
            ReadersStatusText.Text = $"A refresh is already running for {label}.";
            return;
        }

        var ip = reader.Ip.Trim();
        try
        {
            if (!PingMonitorService.IsCanonicalIpv4(ip))
            {
                reader.Online = string.IsNullOrWhiteSpace(ip) ? string.Empty : "Bad IP";
                UpdateReaderOnlineNote();
                ReadersStatusText.Text = $"Cannot refresh {label}: no valid IPv4 address is available.";
                return;
            }

            reader.Online = "Checking...";
            UpdateReaderOnlineNote();
            ReadersStatusText.Text = $"Pinging {label} ({ip})...";
            var result = (await _pingMonitor.PingAsync([ip], lookupNames: false))
                .SingleOrDefault(ping => string.Equals(ping.Ip, ip, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The ping service returned no result for this reader.");
            if (!ReaderRows.Contains(reader))
            {
                ReadersStatusText.Text = $"The reader list changed while refreshing {label}; the result was discarded.";
                return;
            }

            reader.Online = result.Online ? "Online" : "No reply";
            UpdateReaderOnlineNote();
            ReadersStatusText.Text = $"Refreshed {label} ({ip}): {reader.Online} at {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception exception)
        {
            if (ReaderRows.Contains(reader))
            {
                reader.Online = "Unknown";
                UpdateReaderOnlineNote();
            }

            ReadersStatusText.Text = $"Could not refresh {label} ({ip}): {exception.Message}";
        }
        finally
        {
            _readerRowRefreshes.Remove(reader);
        }
    }

    private void AccessPointRow_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow { Item: AccessPointRow accessPoint })
        {
            new AccessPointDetailsWindow(accessPoint) { Owner = this }.Show();
        }
    }

    private void ReaderFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (_readerView is null)
        {
            return;
        }

        _readerView.Refresh();
        UpdateReaderVisibleCount();
    }

    private void UnifiOrigin_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_isInitialized ||
            string.IsNullOrWhiteSpace(_readerNetworkSettings.CertificateSha256) ||
            string.IsNullOrWhiteSpace(_readerNetworkSettings.CertificateOrigin))
        {
            return;
        }

        try
        {
            var current = UnifiNetworkClient.ValidateConsoleOrigin(UnifiOriginInput.Text)
                .GetLeftPart(UriPartial.Authority);
            if (string.Equals(current, _readerNetworkSettings.CertificateOrigin, StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(UnifiFingerprintInput.Text))
            {
                UnifiFingerprintInput.Text = _readerNetworkSettings.CertificateSha256;
            }
            else if (!string.Equals(current, _readerNetworkSettings.CertificateOrigin, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(UnifiFingerprintInput.Text, _readerNetworkSettings.CertificateSha256, StringComparison.OrdinalIgnoreCase))
            {
                UnifiFingerprintInput.Clear();
            }
        }
        catch (ArgumentException)
        {
            if (string.Equals(UnifiFingerprintInput.Text, _readerNetworkSettings.CertificateSha256, StringComparison.OrdinalIgnoreCase))
            {
                UnifiFingerprintInput.Clear();
            }
        }
    }

    private void SaveUnifiKey_Click(object sender, RoutedEventArgs e)
    {
        var apiKey = UnifiApiKeyInput.Password;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            UnifiKeyStatusText.Text = "Enter an API key before saving.";
            return;
        }

        try
        {
            var oldEncryptedKey = _readerNetworkSettings.EncryptedApiKey;
            var oldReentryState = _readerNetworkSettings.NeedsApiKeyReentry;
            _readerNetworkSettings.EncryptedApiKey = ReaderNetworkSettingsStore.EncryptApiKey(apiKey);
            _readerNetworkSettings.NeedsApiKeyReentry = false;
            try
            {
                _readerNetworkSettingsStore.Save(_readerNetworkSettings);
            }
            catch
            {
                _readerNetworkSettings.EncryptedApiKey = oldEncryptedKey;
                _readerNetworkSettings.NeedsApiKeyReentry = oldReentryState;
                throw;
            }

            UnifiApiKeyInput.Clear();
            UnifiKeyStatusText.Text = "API key saved with Windows DPAPI for this Windows user.";
        }
        catch (Exception exception)
        {
            UnifiKeyStatusText.Text = $"Could not save API key: {exception.Message}";
        }
    }

    private void RemoveUnifiKey_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_readerNetworkSettings.EncryptedApiKey) &&
            !_readerNetworkSettings.NeedsApiKeyReentry)
        {
            UnifiKeyStatusText.Text = "No saved API key to remove.";
            return;
        }

        if (MessageBox.Show(
                this,
                "Remove the saved UniFi API key from this Windows user profile?",
                "Remove UniFi API Key",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        var oldEncryptedKey = _readerNetworkSettings.EncryptedApiKey;
        var oldReentryState = _readerNetworkSettings.NeedsApiKeyReentry;
        try
        {
            _readerNetworkSettings.EncryptedApiKey = string.Empty;
            _readerNetworkSettings.NeedsApiKeyReentry = false;
            _readerNetworkSettingsStore.Save(_readerNetworkSettings);
            UnifiApiKeyInput.Clear();
            UnifiKeyStatusText.Text = "Saved API key removed.";
        }
        catch (Exception exception)
        {
            _readerNetworkSettings.EncryptedApiKey = oldEncryptedKey;
            _readerNetworkSettings.NeedsApiKeyReentry = oldReentryState;
            UnifiKeyStatusText.Text = $"Could not remove API key: {exception.Message}";
        }
    }

    private async void CheckUnifi_Click(object sender, RoutedEventArgs e) =>
        await CheckUnifiAsync();

    private async void CheckAccessPointsUnifi_Click(object sender, RoutedEventArgs e) =>
        await CheckAccessPointsUnifiAsync();

    private async void DetectLocalUnifi_Click(object sender, RoutedEventArgs e) =>
        await DetectLocalUnifiAsync();

    private async void DetectUnifiCertificate_Click(object sender, RoutedEventArgs e) =>
        await DetectUnifiCertificateAsync();

    private async void SaveAccessPointSettings_Click(object sender, RoutedEventArgs e) =>
        await SaveAccessPointSettingsAsync();

    private async void RescanAccessPoints_Click(object sender, RoutedEventArgs e) =>
        await RescanAccessPointsAsync();

    private async void PingAccessPoints_Click(object sender, RoutedEventArgs e)
    {
        await PingKnownAccessPointsAsync();
    }

    private async void OpenUnifi_Click(object sender, RoutedEventArgs e) =>
        await OpenUnifiAsync();

    private void CopyAccessPoints_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var lines = new List<string>
            {
                $"AP range: {_readerNetworkSettings.RangeStart} - {_readerNetworkSettings.RangeEnd}",
                $"Access points: {AccessPointTotal.Text}   Online: {AccessPointOnlineCount.Text}   Offline: {AccessPointOfflineCount.Text}",
                "",
                string.Join('\t', new[] { "Ping status", "IP", "Name", "Ping", "UniFi match", "UniFi name",
                    "UniFi status", "Model", "Firmware", "Uptime", "CPU", "Memory", "Uplink",
                    "2.4 GHz", "5 GHz", "AP radio TX retries", "Configured SSIDs / VLANs", "Last seen", "Since" })
            };
            lines.AddRange(AccessPointRows.Select(row => string.Join('\t', new[]
            {
                row.Status, row.Ip, row.Name, row.Ping, row.UnifiMatch, row.Unifi?.Name ?? "",
                row.Unifi?.State ?? "", row.Unifi?.Model ?? "", row.Unifi?.Firmware ?? "", row.Unifi?.Uptime ?? "",
                row.Unifi?.Cpu ?? "", row.Unifi?.Memory ?? "", row.Unifi?.Traffic ?? "",
                row.Unifi?.Radio24 ?? "", row.Unifi?.Radio5 ?? "", row.Unifi?.Retries ?? "",
                row.Unifi?.Networks ?? "", row.LastSeen, row.Since
            })));
            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            AccessPointsStatusText.Text = "Access point list copied to the clipboard.";
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Could not copy access point data: {exception.Message}";
        }
    }

    private void ContinuousPingAccessPoint_Click(object sender, RoutedEventArgs e)
    {
        if (AccessPointsGrid.SelectedItem is not AccessPointRow accessPoint)
        {
            AccessPointsStatusText.Text = "Select an access point first.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("ping.exe", $"-t {accessPoint.Ip}")
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Could not start continuous ping: {exception.Message}";
        }
    }

    private void ForgetAccessPoint_Click(object sender, RoutedEventArgs e)
    {
        if (AccessPointsGrid.SelectedItem is not AccessPointRow accessPoint)
        {
            AccessPointsStatusText.Text = "Select an access point first.";
            return;
        }

        if (MessageBox.Show(
                this,
                $"Forget access point {accessPoint.Ip}? A future range scan can find it again.",
                "Forget Access Point",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        AccessPointRows.Remove(accessPoint);
        try
        {
            SaveReaderNetworkSettings();
            UpdateAccessPointCounts();
            AccessPointsStatusText.Text = $"Forgot {accessPoint.Ip}.";
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Removed from the current view, but could not save: {exception.Message}";
        }
    }

    private void AddAccessPoint_Click(object sender, RoutedEventArgs e)
    {
        var ip = AccessPointIpInput.Text.Trim();
        if (!PingMonitorService.IsCanonicalIpv4(ip))
        {
            AccessPointsStatusText.Text = "Enter a canonical IPv4 address to add an access point.";
            return;
        }

        if (AccessPointRows.Any(row => string.Equals(row.Ip, ip, StringComparison.OrdinalIgnoreCase)))
        {
            AccessPointsStatusText.Text = $"{ip} is already in the access point list.";
            return;
        }

        var row = new AccessPointRow(ip, "", "", isManuallyAdded: true);
        var previousKnownAccessPoints = _readerNetworkSettings.KnownAccessPoints;
        AccessPointRows.Add(row);
        try
        {
            SaveReaderNetworkSettings();
            UpdateAccessPointCounts();
            AccessPointIpInput.Clear();
            AccessPointsStatusText.Text =
                $"Added {ip}. It will be included in pings and UniFi checks even outside the scan range.";
        }
        catch (Exception exception)
        {
            AccessPointRows.Remove(row);
            _readerNetworkSettings.KnownAccessPoints = previousKnownAccessPoints;
            UpdateAccessPointCounts();
            AccessPointsStatusText.Text = $"Could not add {ip}: {exception.Message}";
        }
    }

    private void EventFilter_Changed(object sender, RoutedEventArgs e) =>
        _eventView?.Refresh();

    private async void RefreshEvents_Click(object sender, RoutedEventArgs e) =>
        await RefreshEventsAsync();

    private async void RefreshSql_Click(object sender, RoutedEventArgs e) =>
        await RefreshSqlAsync();

    private void SaveSqlMaintenanceSettings_Click(object sender, RoutedEventArgs e) =>
        SaveSqlMaintenanceSettings();

    private async void RunSqlMaintenance_Click(object sender, RoutedEventArgs e) =>
        await RunSqlMaintenanceAsync();

    private void CopySqlSummary_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(BuildSqlSummary());
            SqlStatusText.Text = "SQL summary copied to the clipboard.";
        }
        catch (Exception exception)
        {
            SqlStatusText.Text = $"Could not copy SQL summary: {exception.Message}";
        }
    }

    private void OpenLastBackup_Click(object sender, RoutedEventArgs e) =>
        OpenBackupLocation(_sqlInfo?.LastBackupPath ?? string.Empty, selectFile: true);

    private void OpenDefaultBackup_Click(object sender, RoutedEventArgs e) =>
        OpenBackupLocation(_sqlInfo?.DefaultBackupPath ?? string.Empty, selectFile: false);

    private void ClearEvents_Click(object sender, RoutedEventArgs e)
    {
        WindowsEvents.Clear();
        _eventsLoaded = true;
        StatusText.Text = "Event view cleared. Refresh Events to reload Windows events.";
    }

    private void ExportHistory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export History",
            Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = ".csv",
            FileName = $"History_Export_{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var entries = HistoryGrid.Items.OfType<HistoryEntry>().ToArray();
            HistoryStore.Export(dialog.FileName, entries);
            StatusText.Text = $"Exported {entries.Length} history entries to {dialog.FileName}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            MessageBox.Show(this, $"Could not export history: {exception.Message}", "Export History",
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = $"Could not export history: {exception.Message}";
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        var confirmation = MessageBox.Show(
            this,
            "Clear the history shown here and delete the saved history files?",
            "Clear History",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _historyStore.Clear();
            HistoryEntries.Clear();
            UpdateHistoryCount();
            StatusText.Text = "History cleared.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not clear saved history: {exception.Message}";
        }
    }

    private async Task RefreshReadersAsync()
    {
        if (_readerLoadBusy)
        {
            return;
        }

        var server = SqlServerInput.Text.Trim();
        if (server.Length == 0)
        {
            ReadersStatusText.Text = "Enter the SQL Server name on the SQL tab before loading readers.";
            return;
        }

        _readerLoadBusy = true;
        ReadersRefreshButton.IsEnabled = false;
        ReadersStatusText.Text = $"Reading reader and swiper units from {server}...";
        try
        {
            var snapshot = await Task.Run(() =>
                _readerDashboardService.Read(server, _sqlInfo?.Database ?? string.Empty));
            var dashboard = ReaderDashboardService.BuildDashboard(snapshot);
            ReaderRows.Clear();
            foreach (var row in dashboard.Rows)
            {
                ReaderRows.Add(row);
            }

            _readerDatabaseName = dashboard.Database;
            _readerServerName = server;
            _readerGeneration++;
            _readersLoaded = true;
            ReadersSwiperCount.Text = dashboard.ActiveSwipers.ToString(CultureInfo.InvariantCulture);
            ReadersSwiperNote.Text = dashboard.RetiredSwipers > 0
                ? $"active ({dashboard.RetiredSwipers} retired not counted)"
                : "active";
            ReadersUnitCount.Text = dashboard.AttachedReaders.ToString(CultureInfo.InvariantCulture);
            ReadersStsCount.Text = dashboard.StsReaders.ToString(CultureInfo.InvariantCulture);
            ReadersStpCount.Text = dashboard.StpReaders.ToString(CultureInfo.InvariantCulture);
            ReadersPausedCount.Text = dashboard.PausedSwipers.ToString(CultureInfo.InvariantCulture);
            ReadersOfflineCount.Text = "—";
            ReadersOnlineNote.Text = "pinging reader addresses...";
            _readerView?.Refresh();
            UpdateReaderVisibleCount();
            var orphanNote = dashboard.OrphanReaders > 0
                ? $" {dashboard.OrphanReaders} reader(s) without a swiper unit are hidden."
                : string.Empty;
            ReadersStatusText.Text =
                $"Loaded from {dashboard.Database} on {server} at {DateTime.Now:HH:mm:ss}.{orphanNote}";
            await PingReaderRowsAsync();
            if (!string.IsNullOrWhiteSpace(_readerNetworkSettings.EncryptedApiKey))
            {
                await CheckUnifiAsync();
            }
        }
        catch (Exception exception)
        {
            ReadersStatusText.Text = $"Could not read reader data from {server}: {exception.Message}";
        }
        finally
        {
            _readerLoadBusy = false;
            ReadersRefreshButton.IsEnabled = true;
        }
    }

    private async Task PingReaderRowsAsync()
    {
        var ips = ReaderRows
            .Where(row => !string.IsNullOrWhiteSpace(row.ReaderId))
            .Select(row => row.Ip.Trim())
            .Where(PingMonitorService.IsCanonicalIpv4)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var invalidRows = ReaderRows
            .Where(row => !string.IsNullOrWhiteSpace(row.ReaderId) &&
                          !string.IsNullOrWhiteSpace(row.Ip) &&
                          !PingMonitorService.IsCanonicalIpv4(row.Ip.Trim()))
            .ToArray();
        foreach (var row in invalidRows)
        {
            row.Online = "Bad IP";
        }

        if (ips.Length == 0)
        {
            UpdateReaderOnlineNote();
            ReadersOnlineNote.Text += " · no valid IPs to ping";
            return;
        }

        try
        {
            var pings = await _pingMonitor.PingAsync(ips, lookupNames: false);
            var byIp = pings.ToDictionary(result => result.Ip, StringComparer.OrdinalIgnoreCase);
            foreach (var row in ReaderRows)
            {
                var ip = row.Ip.Trim();
                if (string.IsNullOrWhiteSpace(row.ReaderId) || ip.Length == 0)
                {
                    row.Online = string.Empty;
                    continue;
                }

                if (!PingMonitorService.IsCanonicalIpv4(ip))
                {
                    row.Online = "Bad IP";
                }
                else if (byIp.TryGetValue(ip, out var result) && result.Online)
                {
                    row.Online = "Online";
                }
                else
                {
                    row.Online = "No reply";
                }
            }

            UpdateReaderOnlineNote();
        }
        catch (Exception exception)
        {
            ReadersOfflineCount.Text = "—";
            ReadersOnlineNote.Text = $"ping failed: {exception.Message}";
        }
    }

    private void UpdateReaderOnlineNote()
    {
        var activeReaders = ReaderRows
            .Where(row => !row.Retired &&
                          !string.IsNullOrWhiteSpace(row.ReaderId) &&
                          !string.IsNullOrWhiteSpace(row.Ip))
            .ToArray();
        var online = activeReaders.Count(row => row.Online == "Online");
        var offline = activeReaders.Count(row => row.Online == "No reply" && row.Paused != "Yes");
        ReadersOfflineCount.Text = offline.ToString(CultureInfo.InvariantCulture);
        ReadersOnlineNote.Text = $"{online} online";
    }

    private bool IsReaderVisible(object item)
    {
        if (item is not ReaderRow row)
        {
            return false;
        }

        if (row.Retired && ShowRetiredReaders.IsChecked != true)
        {
            return false;
        }

        if (ReaderTypeFilter.SelectedItem is ComboBoxItem typeItem &&
            typeItem.Content?.ToString() is { } selectedType &&
            selectedType != "All" &&
            row.Type != selectedType)
        {
            return false;
        }

        var query = ReaderSearchInput.Text.Trim();
        return query.Length == 0 ||
               $"{row.Description} {row.GameId} {row.ReaderId} {row.Ip}"
                   .Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateReaderVisibleCount()
    {
        ReaderVisibleCount.Text = _readerView is null
            ? string.Empty
            : $"{_readerView.Cast<ReaderRow>().Count()} shown of {ReaderRows.Count}";
    }

    private readonly record struct UnifiConnection(
        string Origin, string ApiKey, string Site, string Fingerprint, bool SkipCertificateValidation);

    private bool TryGetUnifiConnection(out UnifiConnection connection, out string error)
    {
        connection = default;
        if (string.IsNullOrWhiteSpace(_readerNetworkSettings.EncryptedApiKey))
        {
            error = "Save a UniFi Network API key in the Readers view first.";
            return false;
        }

        try
        {
            var origin = UnifiNetworkClient.ValidateConsoleOrigin(UnifiOriginInput.Text)
                .GetLeftPart(UriPartial.Authority);
            var fingerprint = UnifiNetworkClient.NormalizeFingerprint(UnifiFingerprintInput.Text);
            var site = UnifiSiteInput.Text.Trim();
            var skip = SkipUnifiCertificateValidation.IsChecked == true;
            if (site.Length > 0 && !Guid.TryParse(site, out _))
                throw new ArgumentException("Site ID must be a UUID.");
            if (fingerprint.Length > 0 && skip)
                throw new ArgumentException("Remove the fingerprint or uncheck Skip certificate verification.");

            var key = ReaderNetworkSettingsStore.DecryptApiKey(_readerNetworkSettings.EncryptedApiKey);
            if (skip && MessageBox.Show(this,
                    $"The certificate for {origin} will not be verified. An impersonating device could receive " +
                    "your API key and network information.\n\nContinue with this check?",
                    "Unverified UniFi Connection", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                error = "UniFi check cancelled.";
                return false;
            }

            connection = new UnifiConnection(origin, key, site, fingerprint, skip);
            error = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private async Task CheckAccessPointsUnifiAsync()
    {
        if (_accessPointUnifiBusy)
            return;

        var rangeStart = _readerNetworkSettings.RangeStart;
        var rangeEnd = _readerNetworkSettings.RangeEnd;
        if (AccessPointRangeStart.Text.Trim() != rangeStart || AccessPointRangeEnd.Text.Trim() != rangeEnd)
        {
            AccessPointsUnifiStatusText.Text = "Save the access point range before checking UniFi.";
            return;
        }

        HashSet<string> addresses;
        try
        {
            addresses = PingMonitorService.GetIpv4Range(rangeStart, rangeEnd)
                .Concat(AccessPointRows.Select(row => row.Ip))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (ArgumentException exception)
        {
            AccessPointsUnifiStatusText.Text = exception.Message;
            return;
        }

        if (!TryGetUnifiConnection(out var connection, out var error))
        {
            AccessPointsUnifiStatusText.Text = error;
            return;
        }

        _accessPointUnifiBusy = true;
        AccessPointsUnifiButton.IsEnabled = false;
        AccessPointsUnifiStatusText.Text = "Loading adopted APs and their UniFi details...";
        var originalRows = AccessPointRows.ToArray();
        var originText = UnifiOriginInput.Text;
        var siteText = UnifiSiteInput.Text;
        var fingerprintText = UnifiFingerprintInput.Text;
        var skipVerification = SkipUnifiCertificateValidation.IsChecked;
        var encryptedKey = _readerNetworkSettings.EncryptedApiKey;
        try
        {
            var result = await _unifiNetworkClient.GetAccessPointsAsync(
                connection.Origin, connection.ApiKey, connection.Site, connection.Fingerprint,
                connection.SkipCertificateValidation, addresses);
            if (originText != UnifiOriginInput.Text || siteText != UnifiSiteInput.Text ||
                fingerprintText != UnifiFingerprintInput.Text ||
                skipVerification != SkipUnifiCertificateValidation.IsChecked ||
                encryptedKey != _readerNetworkSettings.EncryptedApiKey ||
                rangeStart != _readerNetworkSettings.RangeStart || rangeEnd != _readerNetworkSettings.RangeEnd ||
                rangeStart != AccessPointRangeStart.Text.Trim() || rangeEnd != AccessPointRangeEnd.Text.Trim() ||
                !originalRows.SequenceEqual(AccessPointRows))
            {
                AccessPointsUnifiStatusText.Text =
                    "UniFi settings, the AP range, or the AP list changed during the check. Results were discarded; check again.";
                return;
            }

            var groups = result.Devices.GroupBy(device => device.Ip, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
            var rows = AccessPointRows.ToDictionary(row => row.Ip, StringComparer.OrdinalIgnoreCase);
            foreach (var row in AccessPointRows)
            {
                row.Unifi = null;
                row.UnifiMatch = "Not in UniFi";
            }

            var added = false;
            var ambiguous = 0;
            foreach (var (ip, devices) in groups)
            {
                if (devices.Length != 1)
                {
                    ambiguous++;
                    if (rows.TryGetValue(ip, out var existing))
                        existing.UnifiMatch = "Duplicate UniFi IP";
                    continue;
                }

                if (!rows.TryGetValue(ip, out var row))
                {
                    row = new AccessPointRow(ip, "", "");
                    AccessPointRows.Add(row);
                    rows.Add(ip, row);
                    added = true;
                }

                row.Unifi = devices[0];
                row.UnifiMatch = "IP match";
            }

            UpdateAccessPointCounts();
            var notes = new List<string>(result.Warnings);
            if (ambiguous > 0)
                notes.Add($"{ambiguous} duplicate UniFi IP(s) could not be matched.");
            if (added)
            {
                try
                {
                    SaveReaderNetworkSettings();
                }
                catch (Exception exception)
                {
                    notes.Add($"Could not save newly discovered APs: {exception.Message}");
                }
            }

            var tls = connection.SkipCertificateValidation ? " Certificate unverified." : "";
            var warnings = notes.Count > 0 ? $" Warnings: {string.Join("; ", notes)}" : "";
            AccessPointsUnifiStatusText.Text =
                $"UniFi checked at {DateTime.Now:HH:mm:ss}; site {result.SiteId}. " +
                $"{result.Devices.Count} AP(s) matched by IP. Matches are not identity verification.{tls}{warnings}";
        }
        catch (Exception exception)
        {
            AccessPointsUnifiStatusText.Text = $"UniFi AP check failed: {exception.Message} Previous results may be stale.";
        }
        finally
        {
            _accessPointUnifiBusy = false;
            AccessPointsUnifiButton.IsEnabled = true;
        }
    }

    private (string Origin, string Site, string Server, string Database) GetReaderUnifiScope() =>
        (UnifiOriginInput.Text.Trim(), UnifiSiteInput.Text.Trim(), SqlServerInput.Text.Trim(), _readerDatabaseName);

    private async Task CheckUnifiAsync()
    {
        if (_unifiCheckBusy)
        {
            return;
        }

        if (!_readersLoaded)
        {
            UnifiStatusText.Text = "Load the Readers list before checking UniFi.";
            return;
        }

        if (!TryGetUnifiConnection(out var connection, out var error))
        {
            UnifiStatusText.Text = error;
            return;
        }

        var networkScope = GetReaderUnifiScope();
        var addressCounts = ReaderRows
            .Where(row => !string.IsNullOrWhiteSpace(row.ReaderId) &&
                          PingMonitorService.IsCanonicalIpv4(row.Ip.Trim()))
            .GroupBy(row => row.Ip.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        var ips = addressCounts
            .Where(pair => pair.Value == 1)
            .Select(pair => pair.Key)
            .ToArray();
        foreach (var row in ReaderRows)
        {
            ClearReaderUnifiDetails(row, string.Empty);
            var ip = row.Ip.Trim();
            if (!string.IsNullOrWhiteSpace(row.ReaderId) &&
                addressCounts.TryGetValue(ip, out var count) &&
                count > 1)
            {
                row.UnifiStatus = "Duplicate reader IP";
            }
        }

        if (ips.Length == 0)
        {
            UnifiStatusText.Text = "No unique, valid reader IPv4 addresses to check.";
            return;
        }

        _unifiCheckBusy = true;
        CheckUnifiButton.IsEnabled = false;
        var generation = _readerGeneration;
        UnifiStatusText.Text = connection.SkipCertificateValidation
            ? $"Checking {ips.Length} reader IPs with UniFi (certificate unverified)..."
            : $"Checking {ips.Length} reader IPs with UniFi...";
        try
        {
            var result = await _unifiNetworkClient.CheckClientsAsync(
                connection.Origin,
                connection.ApiKey,
                connection.Site,
                ips,
                connection.Fingerprint,
                connection.SkipCertificateValidation);
            if (generation != _readerGeneration)
            {
                throw new InvalidOperationException("The reader list changed during the check. Run Check UniFi again.");
            }
            if (networkScope != GetReaderUnifiScope())
            {
                throw new InvalidOperationException("The UniFi or SQL settings changed during the check. Run Check UniFi again.");
            }

            var resultsByIp = result.Results.ToDictionary(match => match.Ip, StringComparer.OrdinalIgnoreCase);
            foreach (var row in ReaderRows)
            {
                if (string.IsNullOrWhiteSpace(row.ReaderId))
                {
                    continue;
                }

                if (!resultsByIp.TryGetValue(row.Ip.Trim(), out var match))
                {
                    continue;
                }

                ApplyReaderUnifiMatch(row, match);
            }
            var healthErrors = result.Results
                .Where(match => !string.IsNullOrWhiteSpace(match.HealthError))
                .Select(match => $"{match.AccessPoint}: {match.HealthError}")
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var certificateNote = connection.SkipCertificateValidation ? " Certificate unverified." : string.Empty;
            var healthNote = healthErrors.Length > 0
                ? $" AP health errors: {string.Join("; ", healthErrors)}"
                : string.Empty;
            UnifiStatusText.Text =
                $"Checked at {DateTime.Now:HH:mm:ss}; site {result.SiteId}.{certificateNote} " +
                $"IP matches are unverified; not found does not mean offline.{healthNote}";
        }
        catch (Exception exception)
        {
            UnifiStatusText.Text =
                $"UniFi check failed: {exception.Message} Check the local URL, API key and certificate.";
        }
        finally
        {
            _unifiCheckBusy = false;
            CheckUnifiButton.IsEnabled = true;
        }
    }

    private async Task DetectUnifiCertificateAsync()
    {
        Uri origin;
        try
        {
            origin = UnifiNetworkClient.ValidateConsoleOrigin(UnifiOriginInput.Text);
        }
        catch (ArgumentException exception)
        {
            UnifiStatusText.Text = exception.Message;
            return;
        }

        DetectUnifiCertificateButton.IsEnabled = false;
        DetectLocalUnifiButton.IsEnabled = false;
        UnifiStatusText.Text = "Reading the server certificate without sending the API key...";
        try
        {
            var certificate = await _unifiCertificateProbe.ReadAsync(origin);
            var normalizedOrigin = origin.GetLeftPart(UriPartial.Authority);
            var currentOrigin = UnifiNetworkClient.ValidateConsoleOrigin(UnifiOriginInput.Text)
                .GetLeftPart(UriPartial.Authority);
            if (!string.Equals(currentOrigin, normalizedOrigin, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The UniFi URL changed during detection. Run Detect Certificate again.");
            }

            var changed = string.Equals(
                              normalizedOrigin,
                              _readerNetworkSettings.CertificateOrigin,
                              StringComparison.OrdinalIgnoreCase) &&
                          !string.Equals(
                              certificate.Fingerprint,
                              _readerNetworkSettings.CertificateSha256,
                              StringComparison.OrdinalIgnoreCase);
            var warning = changed
                ? "WARNING: This differs from the previously saved fingerprint.\n\n"
                : string.Empty;
            var message =
                $"{warning}Server: {normalizedOrigin}\nSubject: {certificate.Subject}\n" +
                $"Expires: {certificate.Expires}\nCertificate errors: {certificate.CertificateErrors}\n" +
                $"SHA-256: {certificate.Fingerprint}\n\n" +
                "This read did not verify the server. Compare this fingerprint through a separate trusted channel " +
                "before saving it. Save this fingerprint for this address?";
            if (MessageBox.Show(
                    this,
                    message,
                    "Verify UniFi Certificate",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                UnifiStatusText.Text = "Certificate fingerprint not saved.";
                return;
            }

            var oldOrigin = _readerNetworkSettings.CertificateOrigin;
            var oldFingerprint = _readerNetworkSettings.CertificateSha256;
            _readerNetworkSettings.CertificateOrigin = normalizedOrigin;
            _readerNetworkSettings.CertificateSha256 = certificate.Fingerprint;
            try
            {
                _readerNetworkSettingsStore.Save(_readerNetworkSettings);
            }
            catch
            {
                _readerNetworkSettings.CertificateOrigin = oldOrigin;
                _readerNetworkSettings.CertificateSha256 = oldFingerprint;
                throw;
            }

            UnifiFingerprintInput.Text = certificate.Fingerprint;
            SkipUnifiCertificateValidation.IsChecked = false;
            UnifiStatusText.Text = $"Saved certificate fingerprint for {normalizedOrigin}.";
        }
        catch (Exception exception)
        {
            UnifiStatusText.Text = $"Certificate detection failed: {exception.Message}";
        }
        finally
        {
            DetectUnifiCertificateButton.IsEnabled = true;
            DetectLocalUnifiButton.IsEnabled = true;
        }
    }

    private async Task DetectLocalUnifiAsync()
    {
        DetectUnifiCertificateButton.IsEnabled = false;
        DetectLocalUnifiButton.IsEnabled = false;
        UnifiStatusText.Text = "Checking only local HTTPS ports 11143 and 8443. No API key will be sent...";
        try
        {
            var (candidates, failures) = await _unifiCertificateProbe.FindLocalAsync();
            if (candidates.Count == 0)
            {
                UnifiStatusText.Text =
                    $"No local HTTPS listeners found. {string.Join(" ", failures)}";
                return;
            }

            const string warning =
                "These are HTTPS listeners, not verified UniFi installations. Confirm the address is your UniFi server before sending an API key.";
            UnifiCandidate selected;
            if (candidates.Count == 1)
            {
                selected = candidates[0];
                if (MessageBox.Show(
                        this,
                        $"{warning}\n\n{selected.Origin}\n{selected.Subject}\n\nUse this address?",
                        "Local UniFi Candidate",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    UnifiStatusText.Text = "Local detection cancelled.";
                    return;
                }
            }
            else
            {
                var answer = MessageBox.Show(
                    this,
                    $"{warning}\n\nYes: {candidates[0].Origin}\n{candidates[0].Subject}\n\n" +
                    $"No: {candidates[1].Origin}\n{candidates[1].Subject}\n\nCancel: keep the current address.",
                    "Local UniFi Candidates",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (answer == MessageBoxResult.Cancel)
                {
                    UnifiStatusText.Text = "Local detection cancelled.";
                    return;
                }

                selected = answer == MessageBoxResult.Yes ? candidates[0] : candidates[1];
            }

            UnifiOriginInput.Text = selected.Origin;
            UnifiStatusText.Text =
                $"Selected {selected.Origin}. Confirm it is UniFi; detect and verify its certificate before connecting.";
        }
        catch (Exception exception)
        {
            UnifiStatusText.Text = $"Local UniFi detection failed: {exception.Message}";
        }
        finally
        {
            DetectUnifiCertificateButton.IsEnabled = true;
            DetectLocalUnifiButton.IsEnabled = true;
        }
    }

    private async Task SaveAccessPointSettingsAsync()
    {
        IReadOnlyList<string> range;
        if (!int.TryParse(
                AccessPointPingSeconds.Text.Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var pingSeconds) ||
            pingSeconds is < 15 or > 3600)
        {
            AccessPointsStatusText.Text = "Ping interval must be from 15 to 3,600 seconds.";
            return;
        }

        try
        {
            range = PingMonitorService.GetIpv4Range(
                AccessPointRangeStart.Text.Trim(),
                AccessPointRangeEnd.Text.Trim());
        }
        catch (ArgumentException exception)
        {
            AccessPointsStatusText.Text = exception.Message;
            return;
        }

        var address = AccessPointUnifiAddress.Text.Trim();
        if (address.Length > 0 &&
            (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
             uri.Scheme is not ("http" or "https") ||
             !string.IsNullOrEmpty(uri.UserInfo)))
        {
            AccessPointsStatusText.Text = "UniFi address must be an HTTP or HTTPS URL without embedded credentials.";
            return;
        }

        var oldRangeStart = _readerNetworkSettings.RangeStart;
        var oldRangeEnd = _readerNetworkSettings.RangeEnd;
        var oldPingSeconds = _readerNetworkSettings.PingSeconds;
        var oldUnifiAddress = _readerNetworkSettings.UnifiAddress;
        var rangeChanged =
            !string.Equals(_readerNetworkSettings.RangeStart, AccessPointRangeStart.Text.Trim(), StringComparison.Ordinal) ||
            !string.Equals(_readerNetworkSettings.RangeEnd, AccessPointRangeEnd.Text.Trim(), StringComparison.Ordinal);
        _readerNetworkSettings.RangeStart = AccessPointRangeStart.Text.Trim();
        _readerNetworkSettings.RangeEnd = AccessPointRangeEnd.Text.Trim();
        _readerNetworkSettings.PingSeconds = pingSeconds;
        _readerNetworkSettings.UnifiAddress = address;
        try
        {
            SaveReaderNetworkSettings();
            UpdateAccessPointCounts();
            if (_accessPointTimer.IsEnabled)
            {
                _accessPointTimer.Interval = TimeSpan.FromSeconds(pingSeconds);
            }

            AccessPointsStatusText.Text = $"Saved at {DateTime.Now:HH:mm:ss}.";
            if (rangeChanged && ReaderSections.SelectedItem is TabItem { Header: "Access Points" })
            {
                await RescanAccessPointsAsync(range);
            }
        }
        catch (Exception exception)
        {
            _readerNetworkSettings.RangeStart = oldRangeStart;
            _readerNetworkSettings.RangeEnd = oldRangeEnd;
            _readerNetworkSettings.PingSeconds = oldPingSeconds;
            _readerNetworkSettings.UnifiAddress = oldUnifiAddress;
            AccessPointsStatusText.Text = $"Could not save access point settings: {exception.Message}";
        }
    }

    private async Task RescanAccessPointsAsync(IReadOnlyList<string>? validatedRange = null)
    {
        if (_accessPointPingBusy)
        {
            AccessPointsStatusText.Text = "An access point ping is already running.";
            return;
        }

        IReadOnlyList<string> range;
        try
        {
            range = validatedRange ?? PingMonitorService.GetIpv4Range(
                _readerNetworkSettings.RangeStart,
                _readerNetworkSettings.RangeEnd);
        }
        catch (ArgumentException exception)
        {
            AccessPointsStatusText.Text = exception.Message;
            return;
        }

        var addresses = range
            .Concat(AccessPointRows.Select(row => row.Ip))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _accessPointPingBusy = true;
        RescanAccessPointsButton.IsEnabled = false;
        PingAccessPointsButton.IsEnabled = false;
        AccessPointsStatusText.Text =
            $"Scanning {_readerNetworkSettings.RangeStart} - {_readerNetworkSettings.RangeEnd} ({addresses.Length} addresses)...";
        try
        {
            var historyErrors = await UpdateAccessPointsFromPingAsync(
                addresses, fullScan: true, rangeAddresses: range.ToHashSet(StringComparer.OrdinalIgnoreCase));
            _accessPointRangeScanned = true;
            var historyNote = historyErrors.Count > 0
                ? $" History save errors: {string.Join("; ", historyErrors)}"
                : string.Empty;
            AccessPointsStatusText.Text =
                $"Range scanned at {DateTime.Now:HH:mm:ss}. {AccessPointRows.Count} AP(s) found.{historyNote}";
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Access point scan failed: {exception.Message}";
        }
        finally
        {
            _accessPointPingBusy = false;
            RescanAccessPointsButton.IsEnabled = true;
            PingAccessPointsButton.IsEnabled = true;
        }
    }

    private async Task PingKnownAccessPointsAsync()
    {
        if (_accessPointPingBusy)
        {
            return;
        }

        var addresses = AccessPointRows.Select(row => row.Ip).ToArray();
        if (addresses.Length == 0)
        {
            AccessPointsStatusText.Text = "No known access points yet. Click Rescan Range.";
            return;
        }

        _accessPointPingBusy = true;
        RescanAccessPointsButton.IsEnabled = false;
        PingAccessPointsButton.IsEnabled = false;
        try
        {
            var historyErrors = await UpdateAccessPointsFromPingAsync(addresses, fullScan: false);
            var historyNote = historyErrors.Count > 0
                ? $" History save errors: {string.Join("; ", historyErrors)}"
                : string.Empty;
            AccessPointsStatusText.Text =
                $"Pinged at {DateTime.Now:HH:mm:ss}. Next check in {_readerNetworkSettings.PingSeconds} seconds.{historyNote}";
            if (_accessPointTimer.IsEnabled)
            {
                _accessPointTimer.Stop();
                _accessPointTimer.Interval = TimeSpan.FromSeconds(_readerNetworkSettings.PingSeconds);
                _accessPointTimer.Start();
            }
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Access point ping failed: {exception.Message}";
        }
        finally
        {
            _accessPointPingBusy = false;
            RescanAccessPointsButton.IsEnabled = true;
            PingAccessPointsButton.IsEnabled = true;
        }
    }

    private async Task<IReadOnlyList<string>> UpdateAccessPointsFromPingAsync(
        IReadOnlyList<string> addresses,
        bool fullScan,
        IReadOnlySet<string>? rangeAddresses = null)
    {
        var results = await _pingMonitor.PingAsync(addresses, lookupNames: fullScan);
        var byIp = AccessPointRows.ToDictionary(row => row.Ip, StringComparer.OrdinalIgnoreCase);
        var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var changed = false;
        var historyErrors = new List<string>();
        var previouslyScanned = _accessPointRangeScanned;
        foreach (var result in results)
        {
            if (fullScan &&
                rangeAddresses?.Contains(result.Ip) == true &&
                IsExcludedAccessPointHostname(result.HostName))
            {
                if (!byIp.TryGetValue(result.Ip, out var existing) || !existing.IsManuallyAdded)
                {
                    if (existing is not null)
                    {
                        AccessPointRows.Remove(existing);
                        byIp.Remove(result.Ip);
                        changed = true;
                    }

                    continue;
                }
            }

            if (!byIp.TryGetValue(result.Ip, out var row))
            {
                if (!result.Online)
                {
                    continue;
                }

                row = new AccessPointRow(result.Ip, result.HostName, now);
                AccessPointRows.Add(row);
                byIp.Add(result.Ip, row);
                changed = true;
                if (fullScan && previouslyScanned)
                {
                    var historyError = RecordAccessPointHistory(row, "", "Found", "New AP answered in the range scan.");
                    if (historyError is not null)
                    {
                        historyErrors.Add(historyError);
                    }
                }
            }

            if (result.HostName.Length > 0 && row.Name.Length == 0)
            {
                row.Name = result.HostName;
                changed = true;
            }

            var newStatus = result.Online ? "Online" : "Offline";
            if (row.Status != newStatus)
            {
                if (row.Status is "Online" or "Offline")
                {
                    var historyError = RecordAccessPointHistory(row, row.Status, newStatus, "");
                    if (historyError is not null)
                    {
                        historyErrors.Add(historyError);
                    }

                    row.Since = now;
                }
                else if (row.Since.Length == 0)
                {
                    row.Since = now;
                }

                row.Status = newStatus;
            }

            row.Ping = result.RoundtripMilliseconds is { } milliseconds
                ? $"{milliseconds} ms"
                : string.Empty;
            if (result.Online)
            {
                row.LastSeen = now;
            }
        }

        UpdateAccessPointCounts();
        if (changed)
        {
            SaveReaderNetworkSettings();
        }

        return historyErrors;
    }

    internal static bool IsExcludedAccessPointHostname(string hostname) =>
        hostname.Contains("STS", StringComparison.OrdinalIgnoreCase) ||
        hostname.Contains("STP", StringComparison.OrdinalIgnoreCase);

    private string? RecordAccessPointHistory(
        AccessPointRow accessPoint,
        string oldStatus,
        string newStatus,
        string note)
    {
        var label = $"AP {accessPoint.Ip}";
        if (accessPoint.Name.Length > 0)
        {
            label += $" ({accessPoint.Name})";
        }

        var entry = new HistoryEntry(DateTime.Now, label, "Access Point", oldStatus, newStatus, note);
        HistoryEntries.Insert(0, entry);
        UpdateHistoryCount();
        try
        {
            _historyStore.Append(entry);
            return null;
        }
        catch (Exception exception)
        {
            return $"{label}: {exception.Message}";
        }
    }

    private void SaveReaderNetworkSettings()
    {
        _readerNetworkSettings.KnownAccessPoints = AccessPointRows
            .OrderBy(row => row.SortKey, StringComparer.Ordinal)
            .Select(row => new SavedAccessPoint(row.Ip, row.Name, row.LastSeen, row.IsManuallyAdded))
            .ToList();
        _readerNetworkSettingsStore.Save(_readerNetworkSettings);
    }

    private void UpdateAccessPointCounts()
    {
        AccessPointTotal.Text = AccessPointRows.Count.ToString(CultureInfo.InvariantCulture);
        AccessPointOnlineCount.Text = AccessPointRows.Count(row => row.Status == "Online")
            .ToString(CultureInfo.InvariantCulture);
        AccessPointOfflineCount.Text = AccessPointRows.Count(row => row.Status == "Offline")
            .ToString(CultureInfo.InvariantCulture);
        AccessPointRangeNote.Text =
            $"range {_readerNetworkSettings.RangeStart} - {_readerNetworkSettings.RangeEnd}";
    }

    private async Task OpenUnifiAsync()
    {
        var address = _readerNetworkSettings.UnifiAddress.Trim();
        if (address.Length == 0)
        {
            AccessPointsStatusText.Text = "Enter the UniFi address below and save it first.";
            return;
        }

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            AccessPointsStatusText.Text = "The saved UniFi address is not a valid HTTP or HTTPS URL.";
            return;
        }

        var port = GetLocalUnifiPort(uri);
        if (await IsLocalPortOpenAsync(port))
        {
            OpenInBrowser(uri);
            AccessPointsStatusText.Text = "UniFi is running; opened it in your browser.";
            return;
        }

        string? started;
        try
        {
            started = await Task.Run(StartLocalUnifi);
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"Could not start UniFi: {exception.Message}";
            return;
        }

        if (started is null)
        {
            OpenInBrowser(uri);
            AccessPointsStatusText.Text = "UniFi app not found on this server; opened the configured address.";
            return;
        }

        AccessPointsStatusText.Text = "Starting UniFi; the browser will open when it is ready (up to 2 minutes)...";
        try
        {
            for (var attempt = 0; attempt < 60; attempt++)
            {
                if (await IsLocalPortOpenAsync(port))
                {
                    OpenInBrowser(uri);
                    AccessPointsStatusText.Text = $"UniFi started as a {started}; opened it in your browser.";
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(2));
            }

            AccessPointsStatusText.Text =
                "UniFi did not answer within 2 minutes. Check the UniFi application on this server, then try again.";
        }
        catch (Exception exception)
        {
            AccessPointsStatusText.Text = $"UniFi was started, but its readiness check failed: {exception.Message}";
        }
    }

    private static int GetLocalUnifiPort(Uri uri)
    {
        var localHost = uri.Host is "localhost" or "127.0.0.1" ||
                        string.Equals(uri.Host, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        return localHost && !uri.IsDefaultPort ? uri.Port : 8443;
    }

    private static async Task<bool> IsLocalPortOpenAsync(int port)
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private static string? StartLocalUnifi()
    {
        var services = ServiceController.GetServices();
        try
        {
            var unifiService = services.FirstOrDefault(service =>
                string.Equals(service.ServiceName, "UniFi", StringComparison.OrdinalIgnoreCase));
            if (unifiService is not null)
            {
                unifiService.Refresh();
                if (unifiService.Status != ServiceControllerStatus.Running)
                {
                    unifiService.Start();
                    unifiService.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }

                return "service";
            }
        }
        finally
        {
            foreach (var service in services)
            {
                service.Dispose();
            }
        }

        var shortcut = FindUnifiShortcut();
        if (shortcut is null)
        {
            return null;
        }

        Process.Start(new ProcessStartInfo(shortcut) { UseShellExecute = true });
        return "application";
    }

    private static string? FindUnifiShortcut()
    {
        var roots = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        foreach (var root in roots.Where(Directory.Exists))
        {
            var directories = new List<string> { root };
            foreach (var firstLevel in Directory.GetDirectories(root))
            {
                directories.Add(firstLevel);
                directories.AddRange(Directory.GetDirectories(firstLevel));
            }

            foreach (var directory in directories)
            {
                var shortcut = Directory.GetFiles(directory, "UniFi*.lnk")
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (shortcut is not null)
                {
                    return shortcut;
                }
            }
        }

        return null;
    }

    private static void OpenInBrowser(Uri uri)
    {
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private async Task<bool> RefreshServicesAsync()
    {
        if (_isWorking)
        {
            return false;
        }

        _isWorking = true;
        StatusText.Text = "Refreshing services...";
        var historyError = (string?)null;

        try
        {
            var monitoredNames = Services.Where(row => row.MonitoringRequested)
                .Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var monitoringVersions = Services.ToDictionary(row => row.Name, row => row.MonitoringVersion,
                StringComparer.OrdinalIgnoreCase);
            var snapshots = await Task.Run(() => _serviceManager.GetStatuses(monitoredNames));
            var rowsByName = Services.ToDictionary(row => row.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var snapshot in snapshots)
            {
                if (!rowsByName.TryGetValue(snapshot.Name, out var row) ||
                    monitoringVersions[snapshot.Name] != row.MonitoringVersion)
                {
                    continue;
                }

                if (row.IsMonitoring &&
                    _previousStatuses.TryGetValue(snapshot.Name, out var previousStatus) &&
                    !string.Equals(previousStatus, snapshot.Status, StringComparison.Ordinal))
                {
                    var error = RecordHistoryEntry(
                        row,
                        previousStatus,
                        snapshot.Status,
                        "Service state changed");
                    historyError ??= error;
                }

                row.Update(snapshot);
                if (row.IsMonitoring)
                {
                    _previousStatuses[snapshot.Name] = snapshot.Status;
                }
                else
                {
                    _previousStatuses.Remove(snapshot.Name);
                }
            }

            _lastScan = DateTime.Now;
            UpdateSummary();
            StatusText.Text = historyError is null
                ? $"Services refreshed at {_lastScan.Value:T}."
                : $"Services refreshed, but history could not be saved: {historyError}";
            return true;
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not refresh services: {exception.Message}";
            return false;
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task RefreshEventsAsync()
    {
        if (_isWorking)
        {
            return;
        }

        _isWorking = true;
        StatusText.Text = "Reading Windows service events...";
        try
        {
            var events = await Task.Run(_eventLogReader.ReadRecentServiceEvents);
            WindowsEvents.Clear();
            foreach (var entry in events)
            {
                WindowsEvents.Add(entry);
            }

            _eventView?.Refresh();
            _eventsLoaded = true;
            StatusText.Text = $"Loaded {events.Count} matching Service Control Manager events from the last 24 hours.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not read Windows service events: {exception.Message}";
        }
        finally
        {
            _isWorking = false;
        }
    }

    private async Task<bool> RefreshSqlAsync()
    {
        if (_sqlBusy)
        {
            return false;
        }

        var server = SqlServerInput.Text.Trim();
        if (server.Length == 0)
        {
            SqlStatusText.Text = "Enter a SQL Server name or instance.";
            return false;
        }

        _sqlSettings.Server = server;
        try
        {
            _sqlSettingsStore.Save(_sqlSettings);
        }
        catch (Exception exception)
        {
            SqlStatusText.Text = $"Could not save SQL Server settings: {exception.Message}";
            return false;
        }

        _sqlBusy = true;
        SqlRefreshButton.IsEnabled = false;
        RunSqlMaintenanceButton.IsEnabled = false;
        SqlStatusText.Text = $"Reading SQL Server {server}...";
        try
        {
            var info = await Task.Run(() =>
                _sqlDashboardService.ReadDashboard(server, _sqlInfo?.Database ?? string.Empty));
            _sqlInfo = info;
            _lastSqlRefresh = DateTime.Now;
            PopulateSqlDashboard(info);
            RunSqlMaintenanceButton.IsEnabled = true;
            var status = $"Read from {server} at {_lastSqlRefresh.Value:HH:mm:ss}.";
            if (info.Notes.Count > 0)
            {
                status += " " + string.Join(" ", info.Notes);
            }

            SqlStatusText.Text = status;
            return true;
        }
        catch (Exception exception)
        {
            _sqlInfo = null;
            ClearSqlDashboard();
            SqlStatusText.Text = $"Could not read SQL Server {server}: {exception.Message}";
            return false;
        }
        finally
        {
            _sqlBusy = false;
            SqlRefreshButton.IsEnabled = true;
            RunSqlMaintenanceButton.IsEnabled = _sqlInfo is not null;
        }
    }

    private void PopulateSqlDashboard(SqlDashboardInfo info)
    {
        SqlDatabaseVersion.Text = !string.IsNullOrWhiteSpace(info.DatabaseFullVersion)
            ? info.DatabaseFullVersion
            : !string.IsNullOrWhiteSpace(info.DatabaseVersion)
                ? info.DatabaseVersion
                : info.Database.Length > 0 ? "Version not found" : "EMBED database not found";

        var databaseDetails = new List<string>();
        if (!string.IsNullOrWhiteSpace(info.DatabaseVersion))
        {
            databaseDetails.Add($"Version {info.DatabaseVersion}");
        }

        if (!string.IsNullOrWhiteSpace(info.DatabaseInfo))
        {
            databaseDetails.Add($"Informational {info.DatabaseInfo}");
        }

        if (!string.IsNullOrWhiteSpace(info.Database))
        {
            databaseDetails.Add($"Database {info.Database}");
        }

        SqlDatabaseDetails.Text = string.Join("   ·   ", databaseDetails);
        SqlServerEdition.Text = $"{info.FriendlyVersion}  {info.Edition}".Trim();
        SqlServerBuild.Text = string.Join(" · ", new[]
        {
            info.ProductVersion,
            info.ProductLevel,
            info.UpdateLevel
        }.Where(value => !string.IsNullOrWhiteSpace(value))) + $"   ({info.ServerName})";
        SqlServerUptime.Text = info.StartTime is { } startTime
            ? $"Running since {startTime:yyyy-MM-dd HH:mm} ({FormatAge(startTime)})"
            : "Uptime unavailable";

        SqlBackupRows.Clear();
        SqlBackupRows.Add(CreateBackupRow("Full", info.FullBackup, "No full backup on record"));
        SqlBackupRows.Add(CreateBackupRow("Differential", info.DifferentialBackup, "None on record"));
        SqlBackupRows.Add(CreateBackupRow(
            "Transaction log",
            info.LogBackup,
            info.RecoveryModel == "SIMPLE"
                ? "Not used (Simple recovery)"
                : $"None on record ({info.RecoveryModel} recovery)"));
        SqlLastBackupPath.Text = string.IsNullOrWhiteSpace(info.LastBackupPath)
            ? "No backups on record"
            : IsFilePath(info.LastBackupPath)
                ? info.LastBackupPath
                : $"{info.LastBackupPath} (backup device, not a file path)";
        SqlDefaultBackupPath.Text = string.IsNullOrWhiteSpace(info.DefaultBackupPath)
            ? "Unknown (requires SQL Server 2019+ or permission to read)"
            : info.DefaultBackupPath;

        SqlLogSize.Text = info.Database.Length > 0 ? FormatSize(info.LogMb) : "—";
        SqlLogUsed.Text = info.LogMb > 0
            ? $"{FormatSize(info.LogUsedMb)} used ({info.LogUsedMb / info.LogMb:P0})"
            : string.Empty;
        SqlDataSize.Text = info.Database.Length > 0 ? FormatSize(info.DataMb) : "—";
        SqlDataUsed.Text = info.DataMb > 0
            ? $"{FormatSize(info.DataUsedMb)} used ({info.DataUsedMb / info.DataMb:P0})"
            : string.Empty;
        SqlRecoveryModel.Text = string.IsNullOrWhiteSpace(info.RecoveryModel)
            ? "—"
            : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(info.RecoveryModel.ToLowerInvariant());
        SqlLogReuseWait.Text = string.IsNullOrWhiteSpace(info.LogReuseWait)
            ? string.Empty
            : $"Log waiting on: {info.LogReuseWait}";

        SqlFiles.Clear();
        foreach (var file in info.Files)
        {
            SqlFiles.Add(file);
        }

        var warnings = new List<string>();
        if (info.RecoveryModel.Length > 0 &&
            info.RecoveryModel != "SIMPLE" &&
            info.LogBackup is null)
        {
            warnings.Add(
                $"{info.RecoveryModel} recovery has no transaction-log backup on record; the log can keep growing.");
        }

        if (info.DataMb > 0 && info.LogMb > info.DataMb)
        {
            warnings.Add("The transaction log is larger than the data files.");
        }

        if (info.Edition.StartsWith("Express", StringComparison.OrdinalIgnoreCase) && info.DataMb >= 8192)
        {
            warnings.Add($"The data files are {FormatSize(info.DataMb)}; SQL Server Express has a 10 GB database limit.");
        }

        warnings.AddRange(info.Notes);
        SqlWarningsText.Text = string.Join(Environment.NewLine, warnings);
    }

    private void ClearSqlDashboard()
    {
        SqlDatabaseVersion.Text = "—";
        SqlDatabaseDetails.Text = string.Empty;
        SqlServerEdition.Text = "—";
        SqlServerBuild.Text = string.Empty;
        SqlServerUptime.Text = string.Empty;
        SqlBackupRows.Clear();
        SqlFiles.Clear();
        SqlLastBackupPath.Text = "—";
        SqlDefaultBackupPath.Text = "—";
        SqlLogSize.Text = "—";
        SqlLogUsed.Text = string.Empty;
        SqlDataSize.Text = "—";
        SqlDataUsed.Text = string.Empty;
        SqlRecoveryModel.Text = "—";
        SqlLogReuseWait.Text = string.Empty;
        SqlWarningsText.Text = string.Empty;
    }

    private void LoadSqlMaintenanceSettings()
    {
        var settings = _sqlSettings.Maintenance;
        SqlLogicalLogNameInput.Text = settings.LogicalLogName;
        SqlShrinkTargetInput.Text = settings.ShrinkTargetMb.ToString(CultureInfo.InvariantCulture);
        SqlGrowthInput.Text = settings.GrowthMb.ToString(CultureInfo.InvariantCulture);
        SqlMaxSizeInput.Text = settings.MaxSizeMb.ToString(CultureInfo.InvariantCulture);
        SqlBackupDirectoryInput.Text = settings.BackupDirectory;
        UpdateSqlMaintenancePlan(settings);
    }

    private void SaveSqlMaintenanceSettings()
    {
        if (!TryReadSqlMaintenanceSettings(out var settings, out var error))
        {
            SqlMaintenanceSettingsStatus.Text = error;
            return;
        }

        try
        {
            _sqlSettings.Maintenance = settings;
            _sqlSettingsStore.Save(_sqlSettings);
            UpdateSqlMaintenancePlan(settings);
            SqlMaintenanceSettingsStatus.Text = $"Saved at {DateTime.Now:HH:mm:ss}. Backup file: ECS7_Log.trn.";
        }
        catch (Exception exception)
        {
            SqlMaintenanceSettingsStatus.Text = $"Could not save settings: {exception.Message}";
        }
    }

    private bool TryReadSqlMaintenanceSettings(out SqlMaintenanceSettings settings, out string error)
    {
        settings = new SqlMaintenanceSettings
        {
            LogicalLogName = SqlLogicalLogNameInput.Text.Trim(),
            BackupDirectory = SqlBackupDirectoryInput.Text.Trim().TrimEnd('\\')
        };
        if (!int.TryParse(SqlShrinkTargetInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var shrinkTarget))
        {
            error = "Shrink target must be a whole number from 1 to 10,240 MB.";
            return false;
        }

        if (!int.TryParse(SqlGrowthInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var growth))
        {
            error = "File growth must be a whole number from 1 to 10,240 MB.";
            return false;
        }

        if (!int.TryParse(SqlMaxSizeInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxSize))
        {
            error = "Maximum log file size must be a whole number from 1 to 2,097,152 MB.";
            return false;
        }

        settings.ShrinkTargetMb = shrinkTarget;
        settings.GrowthMb = growth;
        settings.MaxSizeMb = maxSize;
        try
        {
            SqlDashboardService.ValidateMaintenanceSettings(settings);
            error = string.Empty;
            return true;
        }
        catch (ArgumentException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private void UpdateSqlMaintenancePlan(SqlMaintenanceSettings settings)
    {
        var backupPath = settings.BackupDirectory.TrimEnd('\\') + @"\ECS7_Log.trn";
        SqlMaintenancePlan.Text =
            $"Backs up ECS7 to {backupPath}, shrinks {settings.LogicalLogName} to {settings.ShrinkTargetMb:N0} MB, " +
            $"then verifies {settings.GrowthMb:N0} MB growth and a {settings.MaxSizeMb:N0} MB maximum.";
    }

    private async Task RunSqlMaintenanceAsync()
    {
        if (_sqlBusy)
        {
            return;
        }

        if (_sqlInfo is null && !await RefreshSqlAsync())
        {
            SqlMaintenanceStatus.Text = "Connect to SQL Server and refresh before running log maintenance.";
            return;
        }

        if (!TryReadSqlMaintenanceSettings(out var settings, out var settingsError))
        {
            SqlMaintenanceStatus.Text = settingsError;
            return;
        }

        try
        {
            _sqlSettings.Maintenance = settings;
            _sqlSettings.Server = SqlServerInput.Text.Trim();
            _sqlSettingsStore.Save(_sqlSettings);
            UpdateSqlMaintenancePlan(settings);
        }
        catch (Exception exception)
        {
            SqlMaintenanceStatus.Text = $"Could not save settings: {exception.Message}";
            return;
        }

        var backupPath = settings.BackupDirectory.TrimEnd('\\') + @"\ECS7_Log.trn";
        var confirmation = MessageBox.Show(
            this,
            $"Back up and shrink ECS7 log file '{settings.LogicalLogName}' on {_sqlSettings.Server}?\n\n" +
            $"Backup: {backupPath}\n" +
            $"Shrink target: {settings.ShrinkTargetMb:N0} MB\n" +
            $"Growth: {settings.GrowthMb:N0} MB; maximum: {settings.MaxSizeMb:N0} MB\n\n" +
            "This is a transaction-log backup, not a full database backup. Ensure your database backups are recoverable. " +
            "A low maximum can cause the transaction log to fill. " +
            "The backup directory is on the SQL Server host, and its SQL Server service account must be able to write there. " +
            "If ECS7_Log.trn already exists, another backup set will be appended. This operation modifies the database. Continue?",
            "Confirm ECS7 log maintenance",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        _sqlBusy = true;
        SqlRefreshButton.IsEnabled = false;
        RunSqlMaintenanceButton.IsEnabled = false;
        SqlMaintenanceStatus.Text = $"Running backup, shrink, and file-setting verification on {_sqlSettings.Server}...";
        string? resultMessage = null;
        try
        {
            var result = await Task.Run(() =>
                _sqlDashboardService.RunLogMaintenance(_sqlSettings.Server, settings));
            resultMessage = result.ShrinkTargetReached
                ? $"Completed at {DateTime.Now:HH:mm:ss}. {result.LogicalLogName} is {result.SizeMb:N1} MB; " +
                  $"{result.ShrinkTargetMb:N0} MB target and file growth settings verified."
                : $"Backup and file settings verified, but {result.LogicalLogName} remains {result.SizeMb:N1} MB " +
                  $"(target {result.ShrinkTargetMb:N0} MB not reached). Log reuse wait: {result.LogReuseWait}.";
        }
        catch (SqlMaintenanceException exception)
        {
            resultMessage = exception.BackupCompleted
                ? $"Log backup succeeded, but {exception.Message}"
                : $"Log maintenance stopped before a successful backup: {exception.Message}";
        }
        catch (Exception exception)
        {
            resultMessage = $"Log maintenance failed: {exception.Message}";
        }
        finally
        {
            _sqlBusy = false;
            SqlRefreshButton.IsEnabled = true;
            RunSqlMaintenanceButton.IsEnabled = _sqlInfo is not null;
        }

        var refreshSucceeded = await RefreshSqlAsync();
        if (!refreshSucceeded && resultMessage is not null)
        {
            resultMessage += $" SQL refresh also failed: {SqlStatusText.Text}";
        }

        if (resultMessage is not null)
        {
            SqlMaintenanceStatus.Text = resultMessage;
        }
    }

    private static SqlBackupRow CreateBackupRow(string kind, SqlBackupInfo? backup, string emptyMessage)
    {
        if (backup is null)
        {
            return new SqlBackupRow(kind, emptyMessage, string.Empty, string.Empty, string.Empty);
        }

        var copyOnly = backup.CopyOnly ? " · copy-only" : string.Empty;
        return new SqlBackupRow(
            kind,
            backup.Finished.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            FormatAge(backup.Finished),
            FormatSize(backup.SizeMb),
            backup.Device + copyOnly);
    }

    private string BuildSqlSummary()
    {
        if (_sqlInfo is not { } info)
        {
            return $"SQL: could not read {_sqlSettings.Server} - {SqlStatusText.Text}";
        }

        var fullVersion = !string.IsNullOrWhiteSpace(info.DatabaseFullVersion)
            ? info.DatabaseFullVersion
            : info.DatabaseVersion;
        return string.Join(Environment.NewLine, new[]
        {
            $"Database: {info.Database} on {_sqlSettings.Server}",
            $"Database full version: {fullVersion}",
            $"Last full backup: {CreateBackupRow("Full", info.FullBackup, "No full backup on record").Finished}",
            $"Last differential backup: {CreateBackupRow("Differential", info.DifferentialBackup, "None on record").Finished}",
            $"Last transaction-log backup: {CreateBackupRow("Transaction log", info.LogBackup, "None on record").Finished}",
            $"Latest backup path: {info.LastBackupPath}",
            $"Default backup folder: {info.DefaultBackupPath}",
            $"Log files: {FormatSize(info.LogMb)}; {FormatSize(info.LogUsedMb)} used",
            $"Data files: {FormatSize(info.DataMb)}; {FormatSize(info.DataUsedMb)} used",
            $"Recovery model: {info.RecoveryModel}",
            $"SQL Server: {info.FriendlyVersion} {info.Edition} {info.ProductVersion} ({info.ServerName})"
        });
    }

    private void OpenBackupLocation(string path, bool selectFile)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            SqlStatusText.Text = "No backup location is available to open.";
            return;
        }

        var openablePath = ResolveOpenablePath(path);
        if (openablePath is null)
        {
            SqlStatusText.Text = $"That location cannot be opened from this PC: {path}";
            return;
        }

        try
        {
            var explorer = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            if (selectFile && File.Exists(openablePath))
            {
                explorer.ArgumentList.Add($"/select,{openablePath}");
            }
            else
            {
                var folder = selectFile ? Path.GetDirectoryName(openablePath) : openablePath;
                if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                {
                    SqlStatusText.Text = $"Folder not reachable from this PC: {folder ?? openablePath}";
                    return;
                }

                explorer.ArgumentList.Add(folder);
            }

            Process.Start(explorer);
        }
        catch (Exception exception)
        {
            SqlStatusText.Text = $"Could not open backup location: {exception.Message}";
        }
    }

    private string? ResolveOpenablePath(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return path;
        }

        if (!IsFilePath(path))
        {
            return null;
        }

        var host = _sqlSettings.Server.Split(['\\', ','], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Replace("tcp:", string.Empty, StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(host) ||
            host is "." or "(local)" or "localhost" or "127.0.0.1" ||
            string.Equals(host, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        return $@"\\{host}\{char.ToUpperInvariant(path[0])}$\{path[3..]}";
    }

    private static bool IsFilePath(string path) =>
        path.Length >= 3 &&
        char.IsAsciiLetter(path[0]) &&
        path[1] == ':' &&
        path[2] == '\\';

    private static string FormatSize(double megabytes) =>
        megabytes >= 1024
            ? $"{megabytes / 1024:N1} GB"
            : $"{megabytes:N0} MB";

    private static string FormatAge(DateTime time)
    {
        var age = DateTime.Now - time;
        if (age.TotalMinutes < 1)
        {
            return "just now";
        }

        if (age.TotalHours < 1)
        {
            return $"{(int)age.TotalMinutes} min ago";
        }

        if (age.TotalDays < 1)
        {
            return $"{age.Hours}h {age.Minutes}m ago";
        }

        return $"{age.Days}d {age.Hours}h ago";
    }

    private bool IsEventVisible(object item)
    {
        if (item is not WindowsEventEntry entry)
        {
            return false;
        }

        return entry.Level switch
        {
            "Information" => InformationFilter.IsChecked == true,
            "Warning" => WarningFilter.IsChecked == true,
            "Error" => ErrorFilter.IsChecked == true,
            "Critical" => CriticalFilter.IsChecked == true,
            _ => false
        };
    }

    private async Task RunServiceActionAsync(ServiceRow row, ServiceAction action)
    {
        if (_isWorking || !row.CanRestart)
        {
            return;
        }

        _isWorking = true;
        row.IsBusy = true;
        StatusText.Text = $"{ActionProgress(action)} {row.DisplayName}...";
        var actionError = (string?)null;
        try
        {
            var definition = ServiceCatalog.All.Single(item => item.Name == row.Name);
            await Task.Run(() => _serviceManager.Execute(definition, action));
        }
        catch (Exception exception)
        {
            actionError = exception.Message;
        }
        finally
        {
            row.IsBusy = false;
            _isWorking = false;
        }

        var note = actionError is null ? "Completed from dashboard" : $"Error: {actionError}";
        var historyError = RecordHistoryEntry(row, row.Status, ActionLabel(action), note);
        var refreshSucceeded = await RefreshServicesAsync();
        var actionStatus = actionError is null
            ? $"{row.DisplayName}: {ActionPastTense(action)}."
            : $"{row.DisplayName}: {actionError}";
        if (refreshSucceeded)
        {
            StatusText.Text = actionStatus;
        }
        else
        {
            StatusText.Text += $" Action result: {actionStatus}";
        }

        if (historyError is not null)
        {
            StatusText.Text += $" History could not be saved: {historyError}";
        }
    }

    private async Task RunBulkActionAsync(ServiceAction action)
    {
        if (_isWorking)
        {
            return;
        }

        if (action != ServiceAction.Start)
        {
            var confirmation = MessageBox.Show(
                this,
                $"{action} all controllable EMBED services?",
                "Confirm service action",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }
        }

        var phases = action == ServiceAction.Restart
            ? new[]
            {
                (Action: ServiceAction.Stop, Definitions: ServiceCatalog.GetControllableInOrder(reverse: true)),
                (Action: ServiceAction.Start, Definitions: ServiceCatalog.GetControllableInOrder())
            }
            : new[]
            {
                (Action: action, Definitions: ServiceCatalog.GetControllableInOrder(
                    reverse: action == ServiceAction.Stop))
            };
        var failures = new List<string>();
        var historyErrors = new List<string>();
        _isWorking = true;
        StatusText.Text = $"{action} All in progress...";

        try
        {
            foreach (var phase in phases)
            {
                foreach (var definition in phase.Definitions)
                {
                    var row = Services.Single(item => item.Name == definition.Name);
                    if (!row.IsInstalled)
                    {
                        continue;
                    }

                    row.IsBusy = true;
                    string? actionError = null;
                    try
                    {
                        await Task.Run(() => _serviceManager.Execute(definition, phase.Action));
                    }
                    catch (Exception exception)
                    {
                        actionError = exception.Message;
                        failures.Add($"{definition.DisplayName}: {exception.Message}");
                    }
                    finally
                    {
                        row.IsBusy = false;
                    }

                    var historyError = RecordHistoryEntry(
                        row,
                        row.Status,
                        $"{action} All",
                        actionError is null ? "Completed from dashboard" : $"Error: {actionError}");
                    if (historyError is not null)
                    {
                        historyErrors.Add($"{definition.DisplayName}: {historyError}");
                    }
                }
            }

        }
        finally
        {
            _isWorking = false;
        }

        var refreshSucceeded = await RefreshServicesAsync();
        var actionStatus = failures.Count == 0
            ? $"{action} All completed."
            : $"{action} All completed with errors: {string.Join("; ", failures)}";
        if (refreshSucceeded)
        {
            StatusText.Text = actionStatus;
        }
        else
        {
            StatusText.Text += $" Action result: {actionStatus}";
        }

        if (historyErrors.Count > 0)
        {
            StatusText.Text += $" History save errors: {string.Join("; ", historyErrors)}";
        }
    }

    private string? RecordHistoryEntry(ServiceRow row, string oldStatus, string newStatus, string note)
    {
        var entry = new HistoryEntry(DateTime.Now, row.DisplayName, row.Group, oldStatus, newStatus, note);
        HistoryEntries.Insert(0, entry);
        UpdateHistoryCount();

        try
        {
            _historyStore.Append(entry);
            return null;
        }
        catch (Exception exception)
        {
            return exception.Message;
        }
    }

    private void UpdateHistoryCount() =>
        HistoryCount.Text = HistoryEntries.Count.ToString();

    private void UpdateSummary()
    {
        var monitored = Services.Where(row => row.IsMonitoring).ToArray();
        var running = monitored.Count(row => row.Status == "Running");
        var stopped = monitored.Count(row => row.Status == "Stopped");
        var other = monitored.Length - running - stopped;

        RunningCount.Text = running.ToString();
        StoppedCount.Text = stopped.ToString();
        OtherCount.Text = other.ToString();
        LastScanText.Text = _lastScan?.ToString("yyyy-MM-dd HH:mm:ss") ?? "—";

        GroupSummaries.Clear();
        foreach (var group in monitored.GroupBy(row => row.Group).OrderBy(group => group.Key))
        {
            GroupSummaries.Add(new GroupHealthSummary(
                group.Key, group.Count(row => row.Status == "Running"), group.Count()));
        }
    }

    private static string ActionLabel(ServiceAction action) =>
        action switch
        {
            ServiceAction.Start => "Start",
            ServiceAction.Stop => "Stop",
            ServiceAction.Restart => "Restart",
            _ => action.ToString()
        };

    private static string ActionPastTense(ServiceAction action) =>
        action switch
        {
            ServiceAction.Start => "Started",
            ServiceAction.Stop => "Stopped",
            ServiceAction.Restart => "Restarted",
            _ => action.ToString()
        };

    private static string ActionProgress(ServiceAction action) =>
        action switch
        {
            ServiceAction.Start => "Starting",
            ServiceAction.Stop => "Stopping",
            ServiceAction.Restart => "Restarting",
            _ => action.ToString()
        };

    private void SupportLoginCheckUser_Click(object sender, RoutedEventArgs e)
    {
        var userName = txtLoginUser.Text?.Trim();
        if (string.IsNullOrEmpty(userName))
        {
            txtLoginStatus.Text = "Please enter a user name.";
            return;
        }

        if (string.IsNullOrEmpty(_sqlSettings?.Server))
        {
            txtLoginStatus.Text = "SQL Server not configured. Please connect to SQL first.";
            return;
        }

        var service = new EmbedDashboard.Services.SupportLoginService(_sqlSettings.Server, _sqlInfo?.Database, Dispatcher);
        service.StatusChanged += (msg) => txtLoginStatus.Text = msg;
        service.CheckUserExists(userName);
    }

    private void SupportLoginApply_Click(object sender, RoutedEventArgs e)
    {
        var userName = txtLoginUser.Text?.Trim();
        var passwordHash = pwdLoginHash?.Password ?? string.Empty;

        if (string.IsNullOrEmpty(userName))
        {
            txtLoginStatus.Text = "Please enter a user name.";
            return;
        }

        if (string.IsNullOrEmpty(passwordHash) || passwordHash.Length != 32)
        {
            txtLoginStatus.Text = "Please enter a valid 32-character password hash.";
            return;
        }

        if (string.IsNullOrEmpty(_sqlSettings?.Server))
        {
            txtLoginStatus.Text = "SQL Server not configured. Please connect to SQL first.";
            return;
        }

        var fullUserName = "EMBED " + userName;
        var result = MessageBox.Show(
            $"Add or reset login '{fullUserName}' with the provided password hash?\r\n\r\nThis will:\r\n• Create the user if it does not exist\r\n• Reset password if it does\r\n• Set User_Type to 1 (support)",
            "Support Login",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.OK)
        {
            ExecuteSupportLoginOperationAsync(userName, passwordHash);
        }
    }

    private async void ExecuteSupportLoginOperationAsync(string userName, string passwordHash)
    {
        var service = new EmbedDashboard.Services.SupportLoginService(_sqlSettings.Server, _sqlInfo?.Database, Dispatcher);
        service.StatusChanged += (msg) =>
        {
            Dispatcher.Invoke(() =>
            {
                txtLoginStatus.Text = msg;
                if (msg.Contains("Success"))
                {
                    pwdLoginHash.Clear();
                    txtLoginUser.Clear();
                }
            });
        };
        await service.CreateOrUpdateUserAsync(userName, passwordHash);
    }

}





