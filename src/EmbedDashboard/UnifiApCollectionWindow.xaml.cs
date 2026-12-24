using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using EmbedDashboard.Models;
using EmbedDashboard.Services;
using Microsoft.Win32;

namespace EmbedDashboard;

public partial class UnifiApCollectionWindow : Window
{
    private readonly UnifiApSshLoginStore _loginStore;
    private bool _loadedSavedLogin;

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
        : this(accessPoints, new UnifiApSshLoginStore())
    {
    }

    internal UnifiApCollectionWindow(IEnumerable<AccessPointRow> accessPoints, UnifiApSshLoginStore loginStore)
    {
        _loginStore = loginStore;
        InitializeComponent();
        AccessPointsList.ItemsSource = accessPoints
            .Select(ap => new ApTarget(ap.Ip, ap.Unifi?.Name ?? ap.Name)).ToArray();
        try
        {
            var saved = _loginStore.Load();
            if (saved is not null)
            {
                UsernameInput.Text = saved.Username;
                AuthenticationInput.SelectedIndex = saved.UsePrivateKey ? 1 : 0;
                KeyPathInput.Text = saved.KeyPath;
                SecretInput.Password = saved.Secret;
                RememberLoginInput.IsChecked = true;
                _loadedSavedLogin = true;
            }
        }
        catch (Exception exception) when (IsLoginStoreError(exception))
        {
            StatusText.Text = $"Could not load saved SSH login: {exception.Message} You can enter it again or remove the saved login.";
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Select SSH private key" };
        if (dialog.ShowDialog(this) == true)
            KeyPathInput.Text = dialog.FileName;
    }

    private void RemoveSavedLogin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _loginStore.Remove();
            _loadedSavedLogin = false;
            RememberLoginInput.IsChecked = false;
            UsernameInput.Clear();
            KeyPathInput.Clear();
            SecretInput.Clear();
            StatusText.Text = "Saved SSH login removed.";
        }
        catch (Exception exception) when (IsLoginStoreError(exception))
        {
            StatusText.Text = $"Could not remove saved SSH login: {exception.Message}";
        }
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
        try
        {
            if (RememberLoginInput.IsChecked == true)
                _loginStore.Save(new UnifiApSshLogin(username, SecretInput.Password, usePrivateKey,
                    usePrivateKey ? keyPath : ""));
            else if (_loadedSavedLogin)
                _loginStore.Remove();
        }
        catch (Exception exception) when (IsLoginStoreError(exception))
        {
            StatusText.Text = $"Could not update saved SSH login: {exception.Message}";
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

    private static bool IsLoginStoreError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or CryptographicException or JsonException or
            FormatException or ArgumentException or InvalidOperationException or NotSupportedException or SecurityException;
}
