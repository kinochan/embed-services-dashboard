using System.IO;
using System.Text.Json;

namespace EmbedDashboard.Services;

internal sealed record UnifiApSshLogin(string Username, string Secret, bool UsePrivateKey, string KeyPath);

internal sealed class UnifiApSshLoginStore
{
    private const string Entropy = "EMBED Services Dashboard AP SSH login";
    private readonly string _path;

    public UnifiApSshLoginStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED", "ServicesDashboard", "ap-ssh-login.dat"))
    {
    }

    internal UnifiApSshLoginStore(string path) => _path = path;

    public UnifiApSshLogin? Load()
    {
        string encrypted;
        try
        {
            encrypted = File.ReadAllText(_path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }

        var json = WindowsProtectedSecret.Unprotect(encrypted, Entropy);
        var login = JsonSerializer.Deserialize<UnifiApSshLogin>(json)
            ?? throw new InvalidDataException("Saved SSH login is empty.");
        Validate(login);
        return login;
    }

    public void Save(UnifiApSshLogin login)
    {
        Validate(login);
        var encrypted = WindowsProtectedSecret.Protect(JsonSerializer.Serialize(login), Entropy);
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the SSH login directory.");
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".ap-ssh-login-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, encrypted);
            File.Move(temporaryPath, _path, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public void Remove() => File.Delete(_path);

    private static void Validate(UnifiApSshLogin login)
    {
        if (string.IsNullOrWhiteSpace(login.Username) || login.Secret is null || login.KeyPath is null ||
            (login.UsePrivateKey ? string.IsNullOrWhiteSpace(login.KeyPath) : login.Secret.Length == 0))
            throw new InvalidDataException("Saved SSH login is incomplete.");
    }
}
