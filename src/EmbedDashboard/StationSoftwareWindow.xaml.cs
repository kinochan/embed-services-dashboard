using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Models;
using EmbedDashboard.Services;
using Microsoft.Win32;

namespace EmbedDashboard;

public partial class StationSoftwareWindow : Window
{
    private readonly SoftwareSettings _settings;
    private readonly Action _save;
    private readonly StationSoftwareService _service = new();
    private readonly ObservableCollection<SoftwarePackage> _packages;
    private bool _busy;

    public StationSoftwareWindow(string target, SoftwareSettings settings, Action save)
    {
        InitializeComponent();
        _settings = settings;
        _save = save;
        _packages = new ObservableCollection<SoftwarePackage>(settings.Packages);
        PackagesGrid.ItemsSource = _packages;
        StationInput.Text = target;
        RootInput.Text = settings.StationRoot;
        StatusText.Text = "Select a package, then Copy or Copy + Install. Administrative shares and WMI access are required.";
        Closing += (_, args) =>
        {
            if (!_busy) return;
            args.Cancel = true;
            StatusText.Text = "Wait for the current software operation to finish before closing.";
        };
    }

    private void SavePackages()
    {
        var old = _settings.Packages;
        _settings.Packages = _packages.ToList();
        try { _save(); }
        catch { _settings.Packages = old; throw; }
    }
    private void SaveRoot_Click(object sender, RoutedEventArgs e)
    {
        var root = RootInput.Text.Trim().TrimEnd('\\');
        if (!StationSoftwareService.ValidRoot(root)) { StatusText.Text = @"Enter a safe local path such as C:\EMBED\Installers."; return; }
        var old = _settings.StationRoot;
        _settings.StationRoot = root;
        try { _save(); StatusText.Text = $"Station folder saved: {root}"; }
        catch (Exception exception) { _settings.StationRoot = old; StatusText.Text = $"Could not save folder: {exception.Message}"; }
    }
    private async void Copy_Click(object sender, RoutedEventArgs e) => await RunAsync(false);
    private async void Install_Click(object sender, RoutedEventArgs e) => await RunAsync(true);
    private async Task RunAsync(bool install)
    {
        if (PackagesGrid.SelectedItem is not SoftwarePackage package) { StatusText.Text = "Select a package first."; return; }
        var station = StationInput.Text.Trim();
        if (!DeviceMonitorService.IsValidName(station)) { StatusText.Text = "Enter a valid station name or IP."; return; }
        if (install && MessageBox.Show(this, $"Copy and install {package.Name} on {station}?\n\nClose the application first. Installer: {package.Installer}\nArguments: {package.Args}",
                "Confirm Remote Install", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var selected = new SoftwarePackage { Name = package.Name, Installer = package.Installer, WholeFolder = package.WholeFolder, Args = package.Args };
        var root = _settings.StationRoot;
        _busy = true;
        Actions.IsEnabled = false;
        PackagesGrid.IsEnabled = false;
        StatusText.Text = $"{(install ? "Copying and installing" : "Copying")} {package.Name} on {station}...";
        try
        {
            var result = await Task.Run(() => _service.Copy(station, root, selected, install));
            package.Result = $"{station}: {result.Message}";
            StatusText.Text = $"{result.Message} Folder: {result.Folder}";
        }
        catch (Exception exception)
        {
            package.Result = $"{station}: Failed";
            StatusText.Text = $"Software operation failed: {exception.Message}";
        }
        finally { _busy = false; PackagesGrid.Items.Refresh(); PackagesGrid.IsEnabled = true; Actions.IsEnabled = true; }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Installers (*.exe;*.msi)|*.exe;*.msi|All files (*.*)|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        InstallerInput.Text = dialog.FileName;
        if (string.IsNullOrWhiteSpace(NameInput.Text)) NameInput.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var name = NameInput.Text.Trim();
        var path = InstallerInput.Text.Trim().Trim('"');
        if (!StationSoftwareService.ValidPackageName(name)) { StatusText.Text = "Enter a valid package name."; return; }
        if (_packages.Any(package => package.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { StatusText.Text = "Package name already exists."; return; }
        if (!File.Exists(path)) { StatusText.Text = "Installer not found on this server."; return; }
        var added = new SoftwarePackage { Name = name, Installer = path, WholeFolder = WholeFolder.IsChecked == true, Args = ArgsInput.Text.Trim() };
        _packages.Add(added);
        try { SavePackages(); NameInput.Clear(); InstallerInput.Clear(); ArgsInput.Clear(); StatusText.Text = $"Added {name}."; }
        catch (Exception exception) { _packages.Remove(added); StatusText.Text = $"Could not save package: {exception.Message}"; }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (PackagesGrid.SelectedItem is not SoftwarePackage package) { StatusText.Text = "Select a package first."; return; }
        if (MessageBox.Show(this, $"Remove {package.Name} from the list? No files will be deleted.", "Remove Package",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var index = _packages.IndexOf(package);
        _packages.Remove(package);
        try { SavePackages(); StatusText.Text = "Package removed."; }
        catch (Exception exception) { _packages.Insert(index, package); StatusText.Text = $"Could not save: {exception.Message}"; }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = StationSoftwareService.UncRoot(StationInput.Text.Trim(), _settings.StationRoot);
            if (PackagesGrid.SelectedItem is SoftwarePackage package)
            {
                if (!StationSoftwareService.ValidPackageName(package.Name)) throw new InvalidOperationException("Invalid package name.");
                path = Path.Combine(path, package.Name);
            }
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception exception) { StatusText.Text = $"Could not open station folder: {exception.Message}"; }
    }

    private void ScanFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Pick the server folder holding installers" };
        if (dialog.ShowDialog(this) != true) return;
        var added = new List<SoftwarePackage>();
        try
        {
            var root = dialog.FolderName;
            var directories = new List<string> { root };
            foreach (var first in Directory.EnumerateDirectories(root))
            {
                if ((File.GetAttributes(first) & FileAttributes.ReparsePoint) != 0) continue;
                directories.Add(first);
                directories.AddRange(Directory.EnumerateDirectories(first).Where(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0));
            }
            var files = directories.SelectMany(directory => Directory.EnumerateFiles(directory))
                .Where(path => Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                               Path.GetExtension(path).Equals(".msi", StringComparison.OrdinalIgnoreCase)).Take(60);
            foreach (var file in files)
            {
                if (_packages.Any(package => package.Installer.Equals(file, StringComparison.OrdinalIgnoreCase))) continue;
                var name = Path.GetFileNameWithoutExtension(file);
                name = new string(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '_' or '-' ? c : '_').ToArray()).Trim(' ', '.');
                if (name.Length == 0) name = "Package";
                var baseName = name;
                for (var index = 2; _packages.Any(package => package.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); index++)
                    name = $"{baseName} ({index})";
                if (!StationSoftwareService.ValidPackageName(name)) continue;
                var package = new SoftwarePackage { Name = name, Installer = file, WholeFolder = Path.GetDirectoryName(file) != root };
                _packages.Add(package); added.Add(package);
            }
            SavePackages();
            StatusText.Text = $"Added {added.Count} package(s). Set silent install arguments before installing.";
        }
        catch (Exception exception)
        {
            foreach (var package in added) _packages.Remove(package);
            StatusText.Text = $"Could not scan or save packages: {exception.Message}";
        }
    }

    private void Packages_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Cancel || e.Row.Item is not SoftwarePackage package) return;
        var original = package.Args;
        Dispatcher.BeginInvoke(() =>
        {
            try { SavePackages(); }
            catch (Exception exception)
            {
                package.Args = original;
                PackagesGrid.Items.Refresh();
                StatusText.Text = $"Could not save package arguments: {exception.Message}";
            }
        });
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
