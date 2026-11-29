using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow : Window
{
    private readonly WindowsServiceManager _serviceManager = new();
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private ICollectionView? _serviceView;
    private bool _isWorking;

    public ObservableCollection<ServiceRow> Services { get; } =
        new(ServiceCatalog.All.Select(definition => new ServiceRow(definition)));

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;
        _serviceView = CollectionViewSource.GetDefaultView(Services);
        ServiceGrid.ItemsSource = _serviceView;
        _refreshTimer.Tick += async (_, _) => await RefreshServicesAsync();
        Loaded += async (_, _) =>
        {
            await RefreshServicesAsync();
            _refreshTimer.Start();
        };
        Closing += (_, _) => _refreshTimer.Stop();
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

    private async Task RefreshServicesAsync()
    {
        if (_isWorking)
        {
            return;
        }

        _isWorking = true;
        StatusText.Text = "Refreshing services...";
        try
        {
            var snapshots = await Task.Run(_serviceManager.GetStatuses);
            var rowsByName = Services.ToDictionary(row => row.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var snapshot in snapshots)
            {
                if (rowsByName.TryGetValue(snapshot.Name, out var row))
                {
                    row.Update(snapshot);
                }
            }

            StatusText.Text = $"Last refreshed {DateTime.Now:T}.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not refresh services: {exception.Message}";
        }
        finally
        {
            _isWorking = false;
        }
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
        try
        {
            var definition = ServiceCatalog.All.Single(item => item.Name == row.Name);
            await Task.Run(() => _serviceManager.Execute(definition, action));
            StatusText.Text = $"{row.DisplayName}: {ActionPastTense(action)}.";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"{row.DisplayName}: {exception.Message}";
        }
        finally
        {
            row.IsBusy = false;
            _isWorking = false;
        }

        await RefreshServicesAsync();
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
                    try
                    {
                        await Task.Run(() => _serviceManager.Execute(definition, phase.Action));
                    }
                    catch (Exception exception)
                    {
                        failures.Add($"{definition.DisplayName}: {exception.Message}");
                    }
                    finally
                    {
                        row.IsBusy = false;
                    }
                }
            }

            StatusText.Text = failures.Count == 0
                ? $"{action} All completed."
                : $"{action} All completed with errors: {string.Join("; ", failures)}";
        }
        finally
        {
            _isWorking = false;
        }

        await RefreshServicesAsync();
    }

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
