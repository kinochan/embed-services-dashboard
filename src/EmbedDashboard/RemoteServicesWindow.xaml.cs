using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class RemoteServicesWindow : Window
{
    private readonly string _target;
    private readonly RemoteDeviceServices _services = new();

    public RemoteServicesWindow(string name, string target)
    {
        InitializeComponent();
        _target = target;
        HostText.Text = $"Remote services: {name} ({target})";
        StatusText.Text = "Uses your Windows account. Remote administration access is required.";
        Loaded += async (_, _) => await RefreshAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        Actions.IsEnabled = false;
        StatusText.Text = "Loading remote services...";
        try
        {
            ServicesGrid.ItemsSource = await Task.Run(() => _services.Read(_target));
            StatusText.Text = "Only TeamViewer, AnyDesk and Print Spooler services can be controlled. AnyDesk.exe is check-only.";
        }
        catch (Exception exception)
        {
            ServicesGrid.ItemsSource = null;
            StatusText.Text = $"Could not load remote services: {exception.Message}";
        }
        finally { Actions.IsEnabled = true; }
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (ServicesGrid.SelectedItem is not RemoteDeviceService service || service.IsProcess)
        {
            StatusText.Text = "Select a service, not a process.";
            return;
        }
        if (sender is not Button { Tag: string actionText } ||
            !Enum.TryParse<ServiceAction>(actionText, out var action)) return;
        if (MessageBox.Show(this, $"{action} {service.Display} on {_target}?", "Remote Service",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Actions.IsEnabled = false;
        StatusText.Text = $"{action} in progress...";
        try
        {
            await Task.Run(() => _services.Execute(_target, service, action));
            await RefreshAsync();
            StatusText.Text = $"{action} completed. {StatusText.Text}";
        }
        catch (Exception exception) { StatusText.Text = $"{action} failed: {exception.Message}"; }
        finally { Actions.IsEnabled = true; }
    }
}
