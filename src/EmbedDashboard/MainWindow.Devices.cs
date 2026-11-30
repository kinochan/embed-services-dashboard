using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EmbedDashboard.Models;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow
{
    private readonly DeviceSettingsStore _deviceSettingsStore = new();
    private readonly DeviceMonitorService _deviceMonitor = new();
    private readonly DeviceSessionService _deviceSessions = new();
    private readonly DispatcherTimer _deviceTimer = new();
    private DeviceSettings _deviceSettings = new();
    private bool _deviceSettingsFailed;
    private bool _deviceCheckBusy;
    private bool _deviceConnectBusy;

    public ObservableCollection<DeviceRow> DeviceRows { get; } = [];

    private void InitializeDevices()
    {
        try
        {
            _deviceSettings = _deviceSettingsStore.Load();
            foreach (var device in _deviceSettings.Devices)
            {
                if (string.IsNullOrEmpty(device.Name) || !DeviceMonitorService.IsValidName(device.Name) ||
                    (!string.IsNullOrEmpty(device.LastKnownIP) && !PingMonitorService.IsCanonicalIpv4(device.LastKnownIP)))
                    throw new InvalidOperationException($"Invalid saved device: {device.Name}.");
                if (!DeviceRows.Any(row => string.Equals(row.Name, device.Name, StringComparison.OrdinalIgnoreCase)))
                    DeviceRows.Add(new DeviceRow(device.Name, device.LastKnownIP ?? "", device.LastSeen ?? ""));
            }
            DeviceStatusText.Text = "Devices are checked with DNS, ping and RDP port 3389.";
        }
        catch (Exception exception)
        {
            DeviceRows.Clear();
            _deviceSettingsFailed = true;
            DeviceStatusText.Text = $"Could not load device settings; changes cannot be saved: {exception.Message}";
        }
        DeviceIntervalInput.Text = _deviceSettings.DeviceSeconds.ToString(CultureInfo.InvariantCulture);
        _deviceTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_deviceSettings.DeviceSeconds, 30, 3600));
        _deviceTimer.Tick += async (_, _) => await CheckDevicesAsync();
    }

    private async void StartDeviceMonitoring()
    {
        if (_deviceSettingsFailed) return;
        _deviceTimer.Start();
        await CheckDevicesAsync();
    }

    private void SaveDevices()
    {
        if (_deviceSettingsFailed)
            throw new InvalidOperationException("The saved device settings could not be loaded.");
        _deviceSettings.Devices = DeviceRows.Select(row => new SavedDevice(row.Name, row.LastKnownIp, row.LastSeen)).ToList();
        _deviceSettingsStore.Save(_deviceSettings);
    }

    private async void AddDevice_Click(object sender, RoutedEventArgs e)
    {
        var name = DeviceNameInput.Text.Trim();
        if (!DeviceMonitorService.IsValidName(name))
        {
            DeviceStatusText.Text = "Use letters, numbers, dots, dashes or underscores for the device name.";
            return;
        }
        if (DeviceRows.Any(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            DeviceStatusText.Text = $"{name} is already in the list.";
            return;
        }
        var row = new DeviceRow(name, "", "");
        DeviceRows.Add(row);
        try
        {
            SaveDevices();
            DeviceNameInput.Clear();
            DeviceStatusText.Text = $"Added {name}.";
            await CheckDevicesAsync();
        }
        catch (Exception exception)
        {
            DeviceRows.Remove(row);
            DeviceStatusText.Text = $"Could not add device: {exception.Message}";
        }
    }

    private void ApplyDeviceInterval_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(DeviceIntervalInput.Text.Trim(), out var seconds) || seconds is < 30 or > 3600)
        {
            DeviceStatusText.Text = "The interval must be between 30 and 3,600 seconds.";
            return;
        }
        var previous = _deviceSettings.DeviceSeconds;
        _deviceSettings.DeviceSeconds = seconds;
        try
        {
            SaveDevices();
            _deviceTimer.Interval = TimeSpan.FromSeconds(seconds);
            DeviceStatusText.Text = $"Device check interval set to {seconds} seconds.";
        }
        catch (Exception exception)
        {
            _deviceSettings.DeviceSeconds = previous;
            DeviceStatusText.Text = $"Could not save interval: {exception.Message}";
        }
    }

    private async void CheckDevices_Click(object sender, RoutedEventArgs e) => await CheckDevicesAsync();

    private async Task CheckDevicesAsync()
    {
        if (_deviceCheckBusy || _deviceSettingsFailed) return;
        if (DeviceRows.Count == 0)
        {
            DeviceStatusText.Text = "Add a device to start monitoring.";
            return;
        }
        _deviceCheckBusy = true;
        CheckDevicesButton.IsEnabled = false;
        DeviceStatusText.Text = "Checking devices...";
        var rows = DeviceRows.ToArray();
        try
        {
            var results = await _deviceMonitor.CheckAsync(rows.Select(row => (row.Name, row.LastKnownIp)).ToArray());
            var errors = new List<string>();
            foreach (var (row, result) in rows.Zip(results))
            {
                if (!DeviceRows.Contains(row)) continue;
                var previous = row.Status;
                row.Status = DeviceMonitorService.Status(result, row.LastKnownIp);
                row.CurrentIp = result.ResolvedIp;
                row.Detail = result.Detail;
                if (result.Ping || result.Rdp)
                {
                    row.LastSeen = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                    if (result.ResolvedIp.Length > 0) row.LastKnownIp = result.ResolvedIp;
                }
                if (previous != "Not checked" &&
                    previous.StartsWith("Online", StringComparison.Ordinal) != row.Status.StartsWith("Online", StringComparison.Ordinal))
                {
                    var entry = new HistoryEntry(DateTime.Now, row.Name, "Device",
                        previous.StartsWith("Online", StringComparison.Ordinal) ? "Online" : "Offline",
                        row.Status.StartsWith("Online", StringComparison.Ordinal) ? "Online" : "Offline", row.Detail);
                    HistoryEntries.Insert(0, entry);
                    try { _historyStore.Append(entry); }
                    catch (Exception exception) { errors.Add($"History: {exception.Message}"); }
                }
            }
            UpdateHistoryCount();
            try { SaveDevices(); }
            catch (Exception exception) { errors.Add($"Save: {exception.Message}"); }
            DeviceStatusText.Text = $"Last check: {DateTime.Now:HH:mm:ss}." +
                                    (errors.Count == 0 ? "" : $" {string.Join("; ", errors)}");
        }
        catch (Exception exception)
        {
            DeviceStatusText.Text = $"Device check failed: {exception.Message}";
        }
        finally
        {
            _deviceCheckBusy = false;
            CheckDevicesButton.IsEnabled = true;
        }
    }

    private void PingDevice_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device)
        {
            DeviceStatusText.Text = "Select a device first.";
            return;
        }
        try { Process.Start(new ProcessStartInfo("ping.exe", $"-t {device.Target}") { UseShellExecute = true }); }
        catch (Exception exception) { DeviceStatusText.Text = $"Could not start ping: {exception.Message}"; }
    }

    private void DeviceServices_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device)
        {
            DeviceStatusText.Text = "Select a device first.";
            return;
        }
        new RemoteServicesWindow(device.Name, device.Target) { Owner = this }.Show();
    }

    private void DeviceSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device) { DeviceStatusText.Text = "Select a device first."; return; }
        if (_deviceSettingsFailed) { DeviceStatusText.Text = "Device settings must load before snapshots."; return; }
        new StationSnapshotWindow(device.Name, device.Target, _deviceSettings, SaveDevices, RecordStationSnapshot) { Owner = this }.ShowDialog();
    }

    private void RecordStationSnapshot(StationSnapshotResult snapshot)
    {
        var entry = new HistoryEntry(DateTime.Now, $"Station snapshot: {snapshot.Host}", "Devices", "", "Saved",
            $"{snapshot.StationType}, {snapshot.Findings.Count(f => f.Severity == "Error")} error(s), " +
            $"{snapshot.Findings.Count(f => f.Severity == "Warning")} warning(s)");
        HistoryEntries.Insert(0, entry);
        UpdateHistoryCount();
        _historyStore.Append(entry);
    }

    private void DeviceAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device) { DeviceStatusText.Text = "Select a device first."; return; }
        new RemoteAdminWindow(device.Name, device.Target) { Owner = this }.Show();
    }

    private void DeviceSoftware_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device) { DeviceStatusText.Text = "Select a device first."; return; }
        if (_deviceSettingsFailed) { DeviceStatusText.Text = "Device settings must load before software management."; return; }
        new StationSoftwareWindow(device.Target, _deviceSettings.Software, SaveDevices) { Owner = this }.ShowDialog();
    }

    private void DiscoverDevices_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceSettingsFailed) { DeviceStatusText.Text = "Device settings must load before discovery."; return; }
        new DeviceDiscoveryWindow(SqlServerInput.Text.Trim(), _deviceSettings.AutoAddDiscovered,
            IsKnownDiscovery, AddDiscoveredDevices, IgnoreDiscoveredDevices, SaveDiscoveryAutoAdd) { Owner = this }.ShowDialog();
    }

    private static IEnumerable<string> DiscoveryKeys(DiscoveryRow row)
    {
        yield return row.Ip;
        if (row.HostName.Length == 0) yield break;
        yield return row.HostName;
        yield return row.HostName.Split('.')[0];
    }

    private bool IsKnownDiscovery(DiscoveryRow row) =>
        DiscoveryKeys(row).Any(key => _deviceSettings.IgnoredHosts.Contains(key, StringComparer.OrdinalIgnoreCase) ||
            DeviceRows.Any(device => string.Equals(device.Name, key, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(device.Name.Split('.')[0], key, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(device.CurrentIp, key, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(device.LastKnownIp, key, StringComparison.OrdinalIgnoreCase)));

    private void AddDiscoveredDevices(IReadOnlyList<DiscoveryRow> rows)
    {
        var added = new List<DeviceRow>();
        foreach (var item in rows)
        {
            if (IsKnownDiscovery(item)) continue;
            var name = DeviceMonitorService.IsValidName(item.HostName) ? item.HostName : item.Ip;
            var row = new DeviceRow(name, item.Ip, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            DeviceRows.Add(row);
            added.Add(row);
        }
        try { SaveDevices(); }
        catch { foreach (var row in added) DeviceRows.Remove(row); throw; }
    }

    private void IgnoreDiscoveredDevices(IReadOnlyList<DiscoveryRow> rows)
    {
        var previous = _deviceSettings.IgnoredHosts.ToList();
        _deviceSettings.IgnoredHosts = previous.Concat(rows.SelectMany(DiscoveryKeys)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        try { SaveDevices(); }
        catch { _deviceSettings.IgnoredHosts = previous; throw; }
    }

    private void SaveDiscoveryAutoAdd(bool enabled)
    {
        var previous = _deviceSettings.AutoAddDiscovered;
        _deviceSettings.AutoAddDiscovered = enabled;
        try { SaveDevices(); }
        catch { _deviceSettings.AutoAddDiscovered = previous; throw; }
    }

    private async void ConnectDevice_Click(object sender, RoutedEventArgs e)
    {
        if (_deviceConnectBusy) return;
        if (DeviceFromSender(sender) is not { } device)
        {
            DeviceStatusText.Text = "Select a device first.";
            return;
        }
        if (device.Status is "Offline" or "Unresolved" &&
            MessageBox.Show(this, $"{device.Name} appears offline. Try connecting anyway?", "Remote Desktop",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var target = device.Target;
        _deviceConnectBusy = true;
        DeviceStatusText.Text = $"Checking interactive sessions on {device.Name}...";
        try
        {
            IReadOnlyList<int>? sessions = null;
            string? error = null;
            try { sessions = await Task.Run(() => _deviceSessions.GetInteractiveSessionIds(target)); }
            catch (Exception exception) { error = exception.Message; }
            if (sessions is { Count: > 0 })
            {
                Process.Start(new ProcessStartInfo("mstsc.exe", $"/v:{target} /shadow:{sessions[0]} /control")
                {
                    UseShellExecute = true
                });
                DeviceStatusText.Text = $"Joining session {sessions[0]} on {device.Name}; the user may be asked for permission.";
            }
            else
            {
                var reason = error is null
                    ? "No interactive desktop session was detected."
                    : $"Could not check signed-in sessions: {error}";
                if (MessageBox.Show(this,
                        $"{reason}\n\nOpen a normal Remote Desktop session to {device.Name}? This can lock or sign out a user.",
                        "Remote Desktop", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    DeviceStatusText.Text = "Remote Desktop cancelled.";
                    return;
                }
                Process.Start(new ProcessStartInfo("mstsc.exe", $"/v:{target}") { UseShellExecute = true });
                DeviceStatusText.Text = $"Opened a normal Remote Desktop session to {device.Name}.";
            }
        }
        catch (Exception exception)
        {
            DeviceStatusText.Text = $"Remote Desktop failed: {exception.Message}";
        }
        finally { _deviceConnectBusy = false; }
    }

    private void RemoveDevice_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceFromSender(sender) is not { } device)
        {
            DeviceStatusText.Text = "Select a device first.";
            return;
        }
        if (MessageBox.Show(this, $"Remove {device.Name} from the list?", "Remove Device",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var index = DeviceRows.IndexOf(device);
        DeviceRows.Remove(device);
        try { SaveDevices(); DeviceStatusText.Text = $"Removed {device.Name}."; }
        catch (Exception exception)
        {
            DeviceRows.Insert(index, device);
            DeviceStatusText.Text = $"Could not remove device: {exception.Message}";
        }
    }

    private DeviceRow? DeviceFromSender(object sender) =>
        sender is Button { Tag: DeviceRow row } ? row : DevicesGrid.SelectedItem as DeviceRow;

    private void DevicesGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as DependencyObject;
        while (element is not null)
        {
            if (element is DataGridDetailsPresenter) return;
            if (element is DataGridRow { IsSelected: true })
            {
                DevicesGrid.SelectedItem = null;
                e.Handled = true;
                return;
            }
            if (element is DataGridRow) return;
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }
    }
}
