using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using EmbedDashboard.Models;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow : Window
{
    private readonly WindowsServiceManager _serviceManager = new();
    private readonly WindowsEventLogReader _eventLogReader = new();
    private readonly SqlDashboardService _sqlDashboardService = new();
    private readonly SqlTabSettingsStore _sqlSettingsStore = new();
    private readonly ThemePreferenceStore _themePreferences = new();
    private readonly HistoryStore _historyStore = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        "ECS7",
        "Dashboard",
        "History"));
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer _systemThemeTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Dictionary<string, string> _previousStatuses = new(StringComparer.OrdinalIgnoreCase);
    private ICollectionView? _serviceView;
    private ICollectionView? _eventView;
    private bool _isWorking;
    private bool _eventsLoaded;
    private bool _isInitialized;
    private bool _sqlBusy;
    private DashboardTheme _themeMode = DashboardTheme.Dark;
    private DashboardTheme _effectiveTheme = DashboardTheme.Dark;
    private DateTime? _lastScan;
    private DateTime? _lastSqlRefresh;
    private SqlTabSettings _sqlSettings = new();
    private SqlDashboardInfo? _sqlInfo;

    public ObservableCollection<ServiceRow> Services { get; } =
        new(ServiceCatalog.All.Select(definition => new ServiceRow(definition)));

    public ObservableCollection<HistoryEntry> HistoryEntries { get; } = [];
    public ObservableCollection<WindowsEventEntry> WindowsEvents { get; } = [];
    public ObservableCollection<GroupHealthSummary> GroupSummaries { get; } = [];
    public ObservableCollection<SqlBackupRow> SqlBackupRows { get; } = [];
    public ObservableCollection<SqlFileInfo> SqlFiles { get; } = [];

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        _serviceView = CollectionViewSource.GetDefaultView(Services);
        _eventView = CollectionViewSource.GetDefaultView(WindowsEvents);
        ServiceGrid.ItemsSource = _serviceView;
        EventsGrid.ItemsSource = _eventView;
        _eventView.Filter = IsEventVisible;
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
            _themeMode = _themePreferences.Load();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not load saved theme: {exception.Message}";
        }

        ThemeSelector.SelectedIndex = (int)_themeMode;
        ApplyTheme();
        _isInitialized = true;
        _refreshTimer.Tick += async (_, _) => await RefreshServicesAsync();
        _systemThemeTimer.Tick += (_, _) => RefreshSystemTheme();
        Loaded += async (_, _) =>
        {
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
        };
        Closing += (_, _) =>
        {
            _refreshTimer.Stop();
            _systemThemeTimer.Stop();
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

    private async void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ServiceRow row })
        {
            await RunServiceActionAsync(row, ServiceAction.Restart);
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

        if (selectedTab.Tag as string == "Events" && !_eventsLoaded)
        {
            await RefreshEventsAsync();
        }
        else if (selectedTab.Tag as string == "Sql" &&
                 (_lastSqlRefresh is null || DateTime.Now - _lastSqlRefresh > TimeSpan.FromMinutes(1)))
        {
            await RefreshSqlAsync();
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
            var snapshots = await Task.Run(_serviceManager.GetStatuses);
            var rowsByName = Services.ToDictionary(row => row.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var snapshot in snapshots)
            {
                if (!rowsByName.TryGetValue(snapshot.Name, out var row))
                {
                    continue;
                }

                if (_previousStatuses.TryGetValue(snapshot.Name, out var previousStatus) &&
                    !string.Equals(previousStatus, snapshot.Status, StringComparison.Ordinal))
                {
                    var error = RecordHistoryEntry(
                        row,
                        previousStatus,
                        snapshot.Status,
                        "Service state changed");
                    historyError ??= error;
                }

                _previousStatuses[snapshot.Name] = snapshot.Status;
                row.Update(snapshot);
            }

            _lastScan = DateTime.Now;
            UpdateSummary(snapshots);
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
        SqlBackupDirectoryInput.Text = settings.BackupDirectory;
        SqlFullBackupAgeInput.Text = settings.FullBackupMaxAgeMinutes.ToString(CultureInfo.InvariantCulture);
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

        if (!int.TryParse(SqlFullBackupAgeInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fullBackupAge))
        {
            error = "Maximum full backup age must be a whole number from 5 to 1,440 minutes.";
            return false;
        }

        settings.ShrinkTargetMb = shrinkTarget;
        settings.GrowthMb = growth;
        settings.FullBackupMaxAgeMinutes = fullBackupAge;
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
            $"then verifies {settings.GrowthMb:N0} MB growth and a 10,240 MB maximum.";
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
            $"Growth: {settings.GrowthMb:N0} MB; maximum: 10,240 MB\n" +
            $"Required recent full backup: {settings.FullBackupMaxAgeMinutes:N0} minutes\n\n" +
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

    private void UpdateSummary(IReadOnlyList<ServiceSnapshot> snapshots)
    {
        var byName = snapshots.ToDictionary(snapshot => snapshot.Name, StringComparer.OrdinalIgnoreCase);
        var running = snapshots.Count(snapshot => snapshot.Status == "Running");
        var stopped = snapshots.Count(snapshot => snapshot.Status == "Stopped");
        var other = snapshots.Count - running - stopped;

        RunningCount.Text = running.ToString();
        StoppedCount.Text = stopped.ToString();
        OtherCount.Text = other.ToString();
        LastScanText.Text = _lastScan?.ToString("yyyy-MM-dd HH:mm:ss") ?? "—";

        GroupSummaries.Clear();
        foreach (var group in ServiceCatalog.All.GroupBy(definition => definition.Group).OrderBy(group => group.Key))
        {
            var definitions = group.ToArray();
            var groupRunning = definitions.Count(definition =>
                byName.TryGetValue(definition.Name, out var snapshot) && snapshot.Status == "Running");
            GroupSummaries.Add(new GroupHealthSummary(group.Key, groupRunning, definitions.Length));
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
}
