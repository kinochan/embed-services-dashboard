using System.Collections.ObjectModel;
using System.ComponentModel;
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
    private DashboardTheme _themeMode = DashboardTheme.Dark;
    private DashboardTheme _effectiveTheme = DashboardTheme.Dark;
    private DateTime? _lastScan;

    public ObservableCollection<ServiceRow> Services { get; } =
        new(ServiceCatalog.All.Select(definition => new ServiceRow(definition)));

    public ObservableCollection<HistoryEntry> HistoryEntries { get; } = [];
    public ObservableCollection<WindowsEventEntry> WindowsEvents { get; } = [];
    public ObservableCollection<GroupHealthSummary> GroupSummaries { get; } = [];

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
        if (e.Source != DashboardTabs ||
            DashboardTabs.SelectedItem is not TabItem { Tag: "Events" } ||
            _eventsLoaded)
        {
            return;
        }

        await RefreshEventsAsync();
    }

    private void EventFilter_Changed(object sender, RoutedEventArgs e) =>
        _eventView?.Refresh();

    private async void RefreshEvents_Click(object sender, RoutedEventArgs e) =>
        await RefreshEventsAsync();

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
