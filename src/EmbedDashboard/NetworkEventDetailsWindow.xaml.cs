using System.Windows;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class NetworkEventDetailsWindow : Window
{
    public NetworkEventDetailsWindow(UnifiLogEvent logEvent)
    {
        InitializeComponent();
        EventDetailsText.Text = string.Join(Environment.NewLine,
            $"Received (local): {logEvent.ReceivedAt:yyyy-MM-dd HH:mm:ss zzz}",
            $"Event: {logEvent.Name}",
            $"Client MAC: {logEvent.ClientMac}",
            $"AP / device: {logEvent.AccessPoint}",
            $"Signal: {logEvent.Signal}",
            $"Reason: {logEvent.Reason}",
            $"Details: {logEvent.Message}");
        CefText.Text = logEvent.RawCef;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
