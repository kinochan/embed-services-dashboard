using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using EmbedDashboard;
using EmbedDashboard.Models;
using EmbedDashboard.Services;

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

        CheckDeviceRowDetails(window);
        CheckAccessPointDetailsColors(window);
        CheckServerLogs(window);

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
        Console.WriteLine("Startup, reader filter, device selection, theme and device window smoke test passed.");
    }

    private static void CheckServerLogs(MainWindow main)
    {
        var tabs = (TabControl)main.FindName("LogProgramTabs");
        var list = (ListBox)main.FindName("LogFiles");
        if (tabs.Items.Count != 11 || !((TabItem)tabs.Items[4]).Header.ToString()!.StartsWith("KIOSK Service"))
            throw new InvalidOperationException("Server log program tabs were not initialized.");
        tabs.SelectedIndex = 4;
        if (list.Items.Count != 0) throw new InvalidOperationException("Unexpected files before scanning.");
        ((ComboBox)main.FindName("LogSeverity")).SelectedIndex = 1;
        ((ComboBox)main.FindName("LogTime")).SelectedIndex = 1;
        tabs.SelectedIndex = 0;
        var fixture = new ListBox { ItemContainerStyle = list.ItemContainerStyle };
        fixture.Items.Add("selected.log");
        var host = new Window { Content = fixture, Width = 400, Height = 200, ShowInTaskbar = false };
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        try
        {
            host.Show();
            fixture.SelectedIndex = 0;
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                var item = (ListBoxItem)fixture.ItemContainerGenerator.ContainerFromIndex(0);
                AssertBrush(item.Foreground, "TextPrimary", "Selected log file text");
                var border = Descendants(item).OfType<Border>().First();
                AssertBrush(border.Background, "SelectedBackground", "Selected log file background");
            }
        }
        finally { host.Close(); ThemeManager.Apply(Application.Current, initialTheme); }
    }

    private static void CheckAccessPointDetailsColors(MainWindow main)
    {
        var expander = (Expander)main.FindName("AccessPointDetails");
        var parent = (Grid)expander.Parent;
        var index = parent.Children.IndexOf(expander);
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        parent.Children.Remove(expander);
        var host = new Window { Content = expander, Width = 800, Height = 300, ShowInTaskbar = false };
        try
        {
            host.Show();
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                AssertBrush(expander.Foreground, "TextPrimary", "AP details foreground");
                var header = Descendants(expander).OfType<ToggleButton>().First();
                AssertBrush(header.Foreground, "TextPrimary", "AP details header");
                var label = Descendants(expander).OfType<TextBlock>().First(item => item.Text == "Firmware: ");
                AssertBrush(label.Foreground, "TextPrimary", "AP details label");
                var value = Descendants(expander).OfType<TextBlock>().First(item => item.Text == "N/A");
                AssertBrush(value.Foreground, "TextPrimary", "AP details value");
            }
        }
        finally
        {
            host.Content = null;
            host.Close();
            parent.Children.Insert(index, expander);
            ThemeManager.Apply(Application.Current, initialTheme);
        }
    }

    private static void CheckDeviceRowDetails(MainWindow main)
    {
        var source = (DataGrid)main.FindName("DevicesGrid");
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        var first = new DeviceRow("SMOKE-ONE", "10.0.0.1", "");
        var second = new DeviceRow("SMOKE-TWO", "10.0.0.2", "");
        var grid = new DataGrid
        {
            ItemsSource = new[] { first, second },
            RowDetailsTemplate = source.RowDetailsTemplate,
            RowDetailsVisibilityMode = DataGridRowDetailsVisibilityMode.VisibleWhenSelected,
            AutoGenerateColumns = true,
            IsReadOnly = true
        };
        var combo = new ComboBox();
        combo.Items.Add(new ComboBoxItem { Content = "Dark" });
        combo.Items.Add(new ComboBoxItem { Content = "Light" });
        combo.SelectedIndex = 0;
        var focusButton = new Button { Content = "Other control" };
        var panel = new DockPanel();
        DockPanel.SetDock(combo, Dock.Top);
        DockPanel.SetDock(focusButton, Dock.Top);
        panel.Children.Add(combo);
        panel.Children.Add(focusButton);
        panel.Children.Add(grid);
        var host = new Window { Content = panel, Width = 800, Height = 400, ShowInTaskbar = false };
        try
        {
            host.Show();
            grid.SelectedItem = first;
            PumpLayout(host);
            AssertDetails(grid, first);
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(first);
                var cell = Descendants(row).OfType<DataGridCell>().First(item => item.IsSelected);
                cell.Focus();
                PumpLayout(host);
                AssertSelectionColors(cell);
                focusButton.Focus();
                PumpLayout(host);
                AssertSelectionColors(cell);
                var toggle = Descendants(combo).OfType<ToggleButton>().First();
                var selectedText = Descendants(toggle).OfType<TextBlock>().First(item => item.Text == "Dark");
                AssertBrush(selectedText.Foreground, "TextPrimary", "Selected combo box text");
            }
            first.CurrentIp = "10.0.0.9";
            PumpLayout(host);
            AssertDetails(grid, first);
            grid.SelectedItem = second;
            PumpLayout(host);
            AssertDetails(grid, second);
        }
        finally { host.Close(); ThemeManager.Apply(Application.Current, initialTheme); }
    }

    private static void AssertSelectionColors(DataGridCell cell)
    {
        AssertBrush(cell.Background, "SelectedBackground", "Selected cell background");
        AssertBrush(cell.Foreground, "TextPrimary", "Selected cell text");
    }

    private static void AssertBrush(Brush actual, string key, string description)
    {
        if (actual is not SolidColorBrush actualBrush ||
            Application.Current.Resources[key] is not SolidColorBrush expected || actualBrush.Color != expected.Color)
            throw new InvalidOperationException($"{description} did not use {key}.");
    }

    private static void PumpLayout(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private static void AssertDetails(DataGrid grid, DeviceRow expected)
    {
        var row = grid.ItemContainerGenerator.ContainerFromItem(expected) as DataGridRow
            ?? throw new InvalidOperationException("Selected device row was not generated.");
        var text = Descendants(row).OfType<TextBlock>()
            .FirstOrDefault(block => block.Inlines.OfType<Run>().Any(run => run.Text == expected.Name))
            ?? throw new InvalidOperationException("Device row details were not displayed.");
        var runs = text.Inlines.OfType<Run>().Select(run => run.Text).ToArray();
        if (!runs.Contains(expected.CurrentIp) || !runs.Contains(expected.LastKnownIp))
            throw new InvalidOperationException("Device row details did not reflect the selected device.");
        var buttons = Descendants(row).OfType<Button>().Where(button => ReferenceEquals(button.Tag, expected)).ToArray();
        if (buttons.Length != 7)
            throw new InvalidOperationException("Device row actions were not bound to the selected device.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void AssertCount(TextBlock count, string expected)
    {
        if (count.Text != expected)
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{count.Text}'.");
        }
    }
}
