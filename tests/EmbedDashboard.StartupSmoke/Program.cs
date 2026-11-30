using System.Windows.Controls;
using EmbedDashboard;
using EmbedDashboard.Models;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var application = new App();
        application.InitializeComponent();
        var window = new MainWindow();

        var count = (TextBlock)window.FindName("ReaderVisibleCount");
        var typeFilter = (ComboBox)window.FindName("ReaderTypeFilter");
        var search = (TextBox)window.FindName("ReaderSearchInput");
        var showRetired = (CheckBox)window.FindName("ShowRetiredReaders");
        AssertCount(count, "0 shown of 0");

        window.ReaderRows.Add(new ReaderRow("STS", "Active", "1", "1", "", "No", "", false));
        window.ReaderRows.Add(new ReaderRow("STP", "Retired", "2", "2", "", "No", "", true));
        typeFilter.SelectedIndex = 2;
        AssertCount(count, "0 shown of 2");
        showRetired.IsChecked = true;
        AssertCount(count, "1 shown of 2");
        search.Text = "missing";
        AssertCount(count, "0 shown of 2");

        var remoteServices = new RemoteServicesWindow("Test", "127.0.0.1");
        remoteServices.Close();
        var credentials = new DeviceCredentialWindow("127.0.0.1", "Test");
        credentials.Close();
        var admin = new RemoteAdminWindow("Test", "127.0.0.1");
        admin.Close();
        var settings = new DeviceSettings();
        var discovery = new DeviceDiscoveryWindow("localhost", false, _ => false, _ => { }, _ => { }, _ => { });
        discovery.Close();
        var snapshot = new StationSnapshotWindow("Test", "127.0.0.1", settings, () => { }, _ => { });
        snapshot.Close();
        var software = new StationSoftwareWindow("127.0.0.1", settings.Software, () => { });
        software.Close();
        window.Close();
        Console.WriteLine("Startup, reader filter and device window smoke test passed.");
    }

    private static void AssertCount(TextBlock count, string expected)
    {
        if (count.Text != expected)
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{count.Text}'.");
        }
    }
}
