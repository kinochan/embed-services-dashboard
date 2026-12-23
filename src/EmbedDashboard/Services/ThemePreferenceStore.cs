using System.IO;

namespace EmbedDashboard.Services;

public sealed class ThemePreferenceStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "EMBED",
        "ServicesDashboard",
        "theme.txt");

    public DashboardTheme Load()
    {
        if (!File.Exists(_path))
        {
            return DashboardTheme.Dark;
        }

        var value = File.ReadAllText(_path).Trim();
        if (Enum.TryParse<DashboardTheme>(value, ignoreCase: true, out var theme))
        {
            return theme;
        }

        throw new InvalidDataException($"The saved theme setting '{value}' is not valid.");
    }

    public void Save(DashboardTheme theme)
    {
        var directory = Path.GetDirectoryName(_path)
            ?? throw new InvalidOperationException("Could not resolve the theme settings directory.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(_path, theme.ToString());
    }
}
