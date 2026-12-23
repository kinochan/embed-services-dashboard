using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Services;
using EmbedDashboard.Models;

namespace EmbedDashboard;

public partial class StationSnapshotWindow : Window
{
    private readonly string _name;
    private readonly string _target;
    private readonly StationSnapshotService _service = new();
    private readonly DeviceSettings _settings;
    private readonly Action _save;
    private readonly Action<StationSnapshotResult> _record;
    private StationSnapshotResult? _result;
    private bool _showAll;
    private bool _busy;

    public StationSnapshotWindow(string name, string target, DeviceSettings settings, Action save, Action<StationSnapshotResult> record)
    {
        InitializeComponent();
        _name = name;
        _target = target;
        _settings = settings;
        _save = save;
        _record = record;
        LogCount.Text = settings.Snapshot.StationLogs.ToString();
        KeepCount.Text = settings.Snapshot.KeepCount.ToString();
        MaxAge.Text = settings.Snapshot.MaxAgeDays.ToString();
        StationTypeInput.SelectedIndex = settings.StationType switch { "Kiosk" => 1, "RedPOS" => 2, "RedPro" => 3, _ => 0 };
        TitleText.Text = $"Station snapshot — {name}";
        StatusText.Text = "Pulling the newest station logs requires administrative file-share access.";
        ShowAllButton.Visibility = Visibility.Collapsed;
        Loaded += async (_, _) => await RunAsync();
        Closing += (_, args) =>
        {
            if (!_busy) return;
            args.Cancel = true;
            StatusText.Text = "Wait for the snapshot to finish before closing.";
        };
    }

    private async void Run_Click(object sender, RoutedEventArgs e) => await RunAsync();

    private async Task RunAsync()
    {
        if (!int.TryParse(LogCount.Text, out var count) || count is < 1 or > 10)
        {
            StatusText.Text = "Logs to pull must be between 1 and 10.";
            return;
        }
        if (!int.TryParse(KeepCount.Text, out var keep) || keep is < 1 or > 100 ||
            !int.TryParse(MaxAge.Text, out var days) || days is < 0 or > 365)
        {
            StatusText.Text = "Keep must be 1 to 100; max days must be 0 to 365.";
            return;
        }
        var stationType = (StationTypeInput.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Auto";
        var oldCount = _settings.Snapshot.StationLogs;
        var oldType = _settings.StationType;
        var oldKeep = _settings.Snapshot.KeepCount;
        var oldDays = _settings.Snapshot.MaxAgeDays;
        _settings.Snapshot.StationLogs = count;
        _settings.Snapshot.KeepCount = keep;
        _settings.Snapshot.MaxAgeDays = days;
        _settings.StationType = stationType;
        try { _save(); }
        catch (Exception exception)
        {
            _settings.Snapshot.StationLogs = oldCount;
            _settings.Snapshot.KeepCount = oldKeep;
            _settings.Snapshot.MaxAgeDays = oldDays;
            _settings.StationType = oldType;
            StatusText.Text = $"Could not save snapshot settings: {exception.Message}";
            return;
        }
        _busy = true;
        RunButton.IsEnabled = false;
        _result = null;
        _showAll = false;
        FindingsGrid.ItemsSource = null;
        DetailText.Clear();
        ShowAllButton.Visibility = Visibility.Collapsed;
        StatusText.Text = "Checking station log sources and collecting files...";
        try
        {
            _result = await Task.Run(() => _service.Run(_name, _target, count, keep, days, stationType));
            TitleText.Text = $"Station snapshot — {_result.Host} ({_result.StationType})";
            UpdateFindings();
            DetailText.Text = string.Join(Environment.NewLine, _result.Probed.Concat(_result.Files));
            StatusText.Text = $"{_result.Findings.Count(f => f.Severity == "Error")} error(s), " +
                              $"{_result.Findings.Count(f => f.Severity == "Warning")} warning(s); " +
                              $"{_result.Lines:N0} lines. Saved at {DateTime.Now:HH:mm:ss}.";
            if (_result.Warnings.Count > 0) StatusText.Text += " " + string.Join(" ", _result.Warnings);
            try { _record(_result); }
            catch (Exception exception) { StatusText.Text += $" Could not record history: {exception.Message}"; }
        }
        catch (Exception exception) { StatusText.Text = $"Could not pull station logs: {exception.Message}"; }
        finally { _busy = false; RunButton.IsEnabled = true; }
    }

    private void UpdateFindings()
    {
        if (_result is null) return;
        FindingsGrid.ItemsSource = _showAll ? _result.Findings : _result.Findings.Take(1).ToArray();
        ShowAllButton.Visibility = _result.Findings.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowAllButton.Content = _showAll ? "Show Main Only" : $"Show All ({_result.Findings.Count})";
    }

    private void Findings_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FindingsGrid.SelectedItem is StationFinding finding)
            DetailText.Text = $"[{finding.Source}] {finding.Finding}\nTimes: {finding.Times}  First: {finding.First}  Last: {finding.Last}\n{StationSnapshotService.RepeatNote(finding)}\n\n{finding.Fix}\n\n{finding.Sample}";
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e) { _showAll = !_showAll; UpdateFindings(); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (_result is null) { StatusText.Text = "Run a snapshot first."; return; }
        try
        {
            Clipboard.SetText(StationSnapshotService.FormatReport(_result.Host, _result.StationType, _result.Findings,
                _result.Probed, _result.Files, _result.Lines) + $"\nSnapshot file: {_result.Zip}");
            StatusText.Text = "Findings copied for the ticket.";
        }
        catch (Exception exception) { StatusText.Text = $"Could not copy findings: {exception.Message}"; }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = _result?.Zip;
            if (path is not null && File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else
            {
                Directory.CreateDirectory(StationSnapshotService.SnapshotsPath);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{StationSnapshotService.SnapshotsPath}\"") { UseShellExecute = true });
            }
        }
        catch (Exception exception) { StatusText.Text = $"Could not open snapshot: {exception.Message}"; }
    }

    private void Rules_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(StationSnapshotService.FindingsPath))
                throw new InvalidOperationException("Run a snapshot first to create the findings list.");
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{StationSnapshotService.FindingsPath}\"") { UseShellExecute = true });
            StatusText.Text = "Edit Match, Regex, Severity, Finding, Fix and optional Source in the findings file.";
        }
        catch (Exception exception) { StatusText.Text = $"Could not open findings list: {exception.Message}"; }
    }
}
