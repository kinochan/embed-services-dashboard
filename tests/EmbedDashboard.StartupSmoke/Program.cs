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

        window.Close();
        Console.WriteLine("Startup and reader filter smoke test passed.");
    }

    private static void AssertCount(TextBlock count, string expected)
    {
        if (count.Text != expected)
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{count.Text}'.");
        }
    }
}
