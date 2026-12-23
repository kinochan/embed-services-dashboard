using System.IO;
using System.Windows;
using EmbedDashboard.Models;
using Microsoft.Win32;

namespace EmbedDashboard;

public partial class UnifiApCollectionWindow : Window
{
    public sealed record ApTarget(string Ip, string Name)
    {
        public string Display => $"{Name} ({Ip})";
    }

    public IReadOnlyList<ApTarget> Targets { get; private set; } = [];
    public string Username { get; private set; } = "";
    public string Secret { get; private set; } = "";
    public string KeyPath { get; private set; } = "";
    public bool UsePrivateKey { get; private set; }
    public TimeZoneInfo Timezone { get; private set; } = TimeZoneInfo.Utc;

    public UnifiApCollectionWindow(IEnumerable<AccessPointRow> accessPoints)
    {
        InitializeComponent();
        AccessPointsList.ItemsSource = accessPoints
            .Select(ap => new ApTarget(ap.Ip, ap.Unifi?.Name ?? ap.Name)).ToArray();
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select SSH private key" };
        if (dialog.ShowDialog(this) == true)
            KeyPathInput.Text = dialog.FileName;
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        var targets = AccessPointsList.SelectedItems.Cast<ApTarget>().ToArray();
        var username = UsernameInput.Text.Trim();
        var usePrivateKey = AuthenticationInput.SelectedIndex == 1;
        var keyPath = KeyPathInput.Text.Trim();
        if (targets.Length == 0 || username.Length == 0 ||
            (usePrivateKey ? !File.Exists(keyPath) : SecretInput.Password.Length == 0))
        {
            StatusText.Text = "Select at least one AP and enter a username and password or an existing private key.";
            return;
        }
        try
        {
            Timezone = TimeZoneInfo.FindSystemTimeZoneById(TimezoneInput.Text.Trim());
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            StatusText.Text = $"Invalid AP timezone: {exception.Message}";
            return;
        }
        Targets = targets;
        Username = username;
        UsePrivateKey = usePrivateKey;
        KeyPath = keyPath;
        Secret = SecretInput.Password;
        SecretInput.Clear();
        DialogResult = true;
    }
}
