using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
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
        
        try
        {
            DeviceStatusText.Text = $"Connecting to {device.Name}...";
            
            LaunchRdpWithCurrentSession(target);
            DeviceStatusText.Text = $"Opened Remote Desktop session to {device.Name}.";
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


    private void LaunchRdpWithCurrentSession(string target)
    {
        try
        {
            var tempRdpPath = Path.Combine(Path.GetTempPath(), $"embed-{Guid.NewGuid()}.rdp");
            
            // Use current Windows user's credentials (no password prompt needed)
            var currentUser = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
            
            // Create .rdp file content without embedded password
            // RDP will use the currently authenticated session
            var rdpContent = $@"full address:s:{target}
username:s:{currentUser}
administrative session:i:1
prompt for credentials:i:1
promptcredentialonce:i:0
";
            
            File.WriteAllText(tempRdpPath, rdpContent);
            
            // Launch RDP with the credentials file
            Process.Start(new ProcessStartInfo("mstsc.exe", $"{tempRdpPath}")
            {
                UseShellExecute = true
            });
            
            // Clean up temp file after a delay (mstsc will have read it by then)
            _ = Task.Delay(2000).ContinueWith(_ => 
            {
                try { File.Delete(tempRdpPath); }
                catch { }
            });
        }
        catch (Exception ex)
        {
            DeviceStatusText.Text = $"Error launching RDP: {ex.Message}";
        }
    }
    private void LaunchRdpWithPassword(string deviceName, string target, int? sessionId = null)
    {
        try
        {
            // Prompt for password
            var passwordWindow = new Window
            {
                Title = $"Enter password for {deviceName}",
                Width = 400,
                Height = 160,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = FindResource("WindowBackground") as Brush,
                Foreground = FindResource("TextPrimary") as Brush,
                ResizeMode = ResizeMode.NoResize
            };

            var grid = new Grid { Margin = new Thickness(20) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = "Password:",
                Margin = new Thickness(0, 0, 0, 8),
                Foreground = FindResource("TextPrimary") as Brush
            };
            Grid.SetRow(label, 0);
            grid.Children.Add(label);

            var passwordBox = new System.Windows.Controls.PasswordBox
            {
                Margin = new Thickness(0, 0, 0, 16),
                Padding = new Thickness(8),
                Background = FindResource("ControlBackground") as Brush,
                Foreground = FindResource("TextPrimary") as Brush,
                BorderBrush = FindResource("ControlBorder") as Brush,
                BorderThickness = new Thickness(1)
            };
            Grid.SetRow(passwordBox, 1);
            grid.Children.Add(passwordBox);

            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid.SetRow(buttonPanel, 2);
            grid.Children.Add(buttonPanel);

            var okButton = new Button
            {
                Content = "Connect",
                Width = 80,
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 8, 0),
                Background = FindResource("Accent") as Brush,
                Foreground = FindResource("TextPrimary") as Brush,
                IsDefault = true
            };

            var cancelButton = new Button
            {
                Content = "Cancel",
                Width = 80,
                Padding = new Thickness(12, 8, 12, 8),
                Background = FindResource("ControlBackground") as Brush,
                Foreground = FindResource("TextPrimary") as Brush,
                IsCancel = true
            };

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);

            passwordWindow.Content = grid;

            okButton.Click += (s, e) =>
            {
                var password = passwordBox.Password;
                passwordWindow.DialogResult = true;
                passwordWindow.Close();

                // Create RDP file with credentials
                var rdpPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"rdp_{Guid.NewGuid()}.rdp");
                try
                {
                    var rdpContent = GenerateRdpContent(target, password, sessionId);
                    System.IO.File.WriteAllText(rdpPath, rdpContent);
                    Process.Start(new ProcessStartInfo(rdpPath) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error: {ex.Message}", "RDP Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    if (System.IO.File.Exists(rdpPath))
                        System.IO.File.Delete(rdpPath);
                }
            };

            cancelButton.Click += (s, e) =>
            {
                passwordWindow.DialogResult = false;
                passwordWindow.Close();
            };

            passwordWindow.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error opening RDP dialog: {ex.Message}", "RDP Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string GenerateRdpContent(string target, string password, int? sessionId)
    {
        var rdp = $@"screen mode id:i:2
use multimon:i:0
desktopwidth:i:1920
desktopheight:i:1080
session bpp:i:32
connection type:i:7
server port:i:3389
full address:s:{target}
username:s:{target}\Administrator
password 51:s:{EncryptRdpPassword(password)}
prompt for credentials on client:i:0
administrative session:i:1
allow font smoothing:i:1
compression:i:1
keyboardhook:i:2
audiomode:i:0
redirectprinters:i:0
redirectcomports:i:0
redirectsmartcards:i:0
redirectclipboard:i:1
redirectposdevices:i:0
autoreconnection enabled:i:1
authentication level:i:0
negotiate security layer:i:1
enablecredsspsupport:i:1
promptcredentialonce:i:0
remoteapplicationmode:i:0
alternate shell:s:
shell working directory:s:
gatewayhostname:s:
gatewayusagemethod:i:4
gatewaycredentialssource:i:4
gatewaycredentialslocation:i:0
gatewayprofileusagemethod:i:0
promptcredentialonce:i:0
use redirection server name:i:0
rdgiskdcproxy:i:0
kdcproxyname:s:";

        if (sessionId.HasValue)
            rdp += $"\nsession bpp:i:32\nshell working directory:s:\nnew session bpp:i:32\nshadow:i:{sessionId}";

        return rdp;
    }

    private string EncryptRdpPassword(string password)
    {
        byte[] data = System.Text.Encoding.Unicode.GetBytes(password);
        byte[] key = { 0xA0, 0x2D, 0x3A };
        for (int i = 0; i < data.Length; i++)
            data[i] ^= key[i % key.Length];
        return Convert.ToBase64String(data);
    }

    private void LaunchRdpWithCredentials(string target, string username, string password)
    {
        try
        {
            var tempRdpPath = Path.Combine(Path.GetTempPath(), $"embed-{Guid.NewGuid()}.rdp");
            
            // Encrypt password using RDP encryption (XOR with specific key and Base64 encode)
            var encryptedPassword = EncryptRdpPassword(password);
            
            // Create .rdp file content with embedded credentials
            var rdpContent = $@"full address:s:{target}
username:s:{username}
password 51:s:{encryptedPassword}
administrative session:i:1
prompt for credentials:i:0
promptcredentialonce:i:0
";
            
            File.WriteAllText(tempRdpPath, rdpContent);
            
            // Launch RDP with the credentials file
            Process.Start(new ProcessStartInfo("mstsc.exe", $"{tempRdpPath}")
            {
                UseShellExecute = true
            });
            
            // Clean up temp file after a delay (mstsc will have read it by then)
            _ = Task.Delay(2000).ContinueWith(_ => 
            {
                try { File.Delete(tempRdpPath); }
                catch { }
            });
        }
        catch (Exception ex)
        {
            DeviceStatusText.Text = $"Error launching RDP: {ex.Message}";
        }
    }

    private bool PromptForPassword(string deviceName, out string username, out string password)
    {
        username = string.Empty;
        password = string.Empty;
        
        string tempUsername = string.Empty;
        string tempPassword = string.Empty;

        var window = new Window
        {
            Title = "Remote Desktop Credentials",
            Width = 350,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Background = FindResource("WindowBackground") as Brush,
            Foreground = FindResource("TextPrimary") as Brush,
            ShowInTaskbar = false
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto }
            },
            Margin = new Thickness(16)
        };

        var titleBlock = new TextBlock
        {
            Text = $"Enter credentials for {deviceName}:",
            Margin = new Thickness(0, 0, 0, 12),
            FontSize = 14,
            FontWeight = FontWeights.Bold
        };
        Grid.SetColumnSpan(titleBlock, 2);
        grid.Children.Add(titleBlock);

        var userLabel = new TextBlock
        {
            Text = "Username:",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetRow(userLabel, 1);
        grid.Children.Add(userLabel);

        var userBox = new TextBox
        {
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(8)
        };
        Grid.SetRow(userBox, 1);
        Grid.SetColumn(userBox, 1);
        userBox.Focus();
        grid.Children.Add(userBox);

        var passLabel = new TextBlock
        {
            Text = "Password:",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetRow(passLabel, 2);
        grid.Children.Add(passLabel);

        var passBox = new PasswordBox
        {
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(8)
        };
        Grid.SetRow(passBox, 2);
        Grid.SetColumn(passBox, 1);
        grid.Children.Add(passBox);

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        Grid.SetRow(buttonPanel, 4);
        Grid.SetColumnSpan(buttonPanel, 2);
        grid.Children.Add(buttonPanel);

        var okButton = new Button
        {
            Content = "Connect",
            Width = 80,
            Padding = new Thickness(12, 8, 12, 8),
            IsDefault = true
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            Width = 80,
            Padding = new Thickness(12, 8, 12, 8),
            IsCancel = true
        };

        buttonPanel.Children.Add(okButton);
        buttonPanel.Children.Add(cancelButton);

        var scrollViewer = new ScrollViewer { Content = grid };
        window.Content = scrollViewer;

        okButton.Click += (s, e) =>
        {
            tempUsername = userBox.Text;
            tempPassword = passBox.Password;
            window.DialogResult = true;
        };

        cancelButton.Click += (s, e) => window.DialogResult = false;

        bool result = window.ShowDialog() == true;
        if (result)
        {
            username = tempUsername;
            password = tempPassword;
        }
        return result;
    }
}


