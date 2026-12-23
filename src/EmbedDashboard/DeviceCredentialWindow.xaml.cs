using System.Security;
using System.Windows;

namespace EmbedDashboard;

public partial class DeviceCredentialWindow : Window
{
    public string Username => UsernameInput.Text.Trim();
    public SecureString TakePassword()
    {
        var password = PasswordInput.SecurePassword;
        PasswordInput.Clear();
        return password;
    }

    public DeviceCredentialWindow(string target, string name)
    {
        InitializeComponent();
        PromptText.Text = $"Enter an administrator account for {target}. Credentials are not saved.";
        var shortName = name.Split('.')[0];
        UsernameInput.Text = System.Net.IPAddress.TryParse(shortName, out _) ? "emb-ecs" : $@"{shortName}\emb-ecs";
    }

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        using var password = PasswordInput.SecurePassword;
        if (Username.Length == 0 || password.Length == 0)
        {
            PromptText.Text = "Enter a username and password.";
            return;
        }
        DialogResult = true;
    }
}
