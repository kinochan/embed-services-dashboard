using System.Security;
using System.Windows;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class RemoteAdminWindow : Window
{
    private readonly string _name;
    private readonly RemoteAdminService _service = new();
    private string _listHost = "";
    private bool _busy;

    public RemoteAdminWindow(string name, string target)
    {
        InitializeComponent();
        _name = name;
        HostInput.Text = target;
        StatusText.Text = "Check connection and RDP status before making changes.";
        Closing += (_, args) =>
        {
            if (!_busy) return;
            args.Cancel = true;
            StatusText.Text = "Wait for the current remote task to finish before closing.";
        };
    }

    private async Task RunAsync<T>(string description, Func<string, string, SecureString, T> action, Action<T> completed)
    {
        var target = HostInput.Text.Trim();
        if (!DeviceMonitorService.IsValidName(target)) { StatusText.Text = "Enter a valid computer name or IP."; return; }
        var credential = new DeviceCredentialWindow(target, _name) { Owner = this };
        if (credential.ShowDialog() != true) { StatusText.Text = "Cancelled; no remote task was run."; return; }
        using var password = credential.TakePassword();
        var username = credential.Username;
        _busy = true;
        TopActions.IsEnabled = false;
        BottomActions.IsEnabled = false;
        StatusText.Text = $"{description} on {target}...";
        try { completed(await Task.Run(() => action(target, username, password))); }
        catch (Exception exception) { StatusText.Text = $"Remote task failed: {exception.Message} Check administrator permissions and WMI/DCOM access."; }
        finally { _busy = false; TopActions.IsEnabled = true; BottomActions.IsEnabled = true; }
    }

    private async void Check_Click(object sender, RoutedEventArgs e) =>
        await RunAsync("Checking RDP and firewall", _service.CheckRdp, result => StatusText.Text = result);

    private async void EnableRdp_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Enable RDP, network-level authentication and firewall rules on {HostInput.Text.Trim()}?",
                "Confirm Remote Change", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunAsync("Enabling RDP", _service.EnableRdp, result => StatusText.Text = result);
    }

    private async void EnableWinRm_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Run 'winrm quickconfig -force' on {HostInput.Text.Trim()}? This enables the WinRM service, an HTTP listener and firewall rules.",
                "Confirm Remote Change", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunAsync("Configuring WinRM", _service.EnableWinRm, result => StatusText.Text = result);
    }

    private async void LoadServices_Click(object sender, RoutedEventArgs e)
    {
        _listHost = "";
        ServicesGrid.ItemsSource = null;
        var host = HostInput.Text.Trim();
        await RunAsync("Checking services", _service.ReadServices, result =>
        {
            ServicesGrid.ItemsSource = result;
            _listHost = host;
            StatusText.Text = $"Loaded {result.Count} service/process checks. AnyDesk.exe is check-only.";
        });
    }

    private async void StartService_Click(object sender, RoutedEventArgs e) => await ServiceActionAsync(false);
    private async void RestartService_Click(object sender, RoutedEventArgs e) => await ServiceActionAsync(true);

    private async Task ServiceActionAsync(bool restart)
    {
        if (ServicesGrid.SelectedItem is not RemoteDeviceService row || row.IsProcess)
        { StatusText.Text = "Select a service, not a process."; return; }
        if (!string.Equals(_listHost, HostInput.Text.Trim(), StringComparison.OrdinalIgnoreCase))
        { StatusText.Text = "Reload services for the current host first."; return; }
        var verb = restart ? "Restart" : "Start";
        if (MessageBox.Show(this, $"{verb} {row.Display} on {_listHost}?", "Confirm Remote Service Action",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunAsync($"{verb}ing {row.Name}", (host, user, password) => _service.RunService(host, user, password, row.Name, restart),
            result => StatusText.Text = result);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
