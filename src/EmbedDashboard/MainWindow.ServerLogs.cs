using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow
{
    private sealed class LogGroup(string name)
    {
        public string Name { get; } = name;
        public List<ServerLogFile> Files { get; } = [];
        public ServerLogFile? Selected { get; set; }
        public ServerLogTail? Tail { get; set; }
    }

    private readonly ServerLogService _serverLogs = new();
    private bool _logsReady;
    private bool _logsLoaded;
    private bool _logsBusy;
    private bool _updatingLogSelection;

    private LogGroup? CurrentLogGroup => (LogProgramTabs.SelectedItem as TabItem)?.Tag as LogGroup;

    private void InitializeServerLogs()
    {
        foreach (var name in ServerLogService.Groups)
            LogProgramTabs.Items.Add(new TabItem { Header = $"{name} (0)", Tag = new LogGroup(name) });
        LogProgramTabs.SelectedIndex = 0;
        _logsReady = true;
        ShowLogGroup();
    }

    private void SetLogBusy(bool busy)
    {
        _logsBusy = busy;
        LogRefreshButton.IsEnabled = !busy;
        LogProgramTabs.IsEnabled = !busy;
        LogFiles.IsEnabled = !busy;
    }

    private async void LogRefresh_Click(object sender, RoutedEventArgs e) => await ScanServerLogsAsync();

    private async Task ScanServerLogsAsync()
    {
        if (_logsBusy) return;
        SetLogBusy(true);
        LogStatus.Text = $"Scanning {ServerLogService.LogRoot}...";
        try
        {
            var scan = await Task.Run(() => _serverLogs.Scan(ServerLogService.LogRoot, DateTime.Now));
            _updatingLogSelection = true;
            try
            {
                foreach (TabItem tab in LogProgramTabs.Items)
                {
                    var group = (LogGroup)tab.Tag;
                    group.Files.Clear();
                    group.Files.AddRange(scan.Files.Where(file => file.Group == group.Name));
                    group.Selected = null;
                    group.Tail = null;
                    tab.Header = $"{group.Name} ({group.Files.Count})";
                }
                ShowLogGroup();
            }
            finally { _updatingLogSelection = false; }
            _logsLoaded = true;
            LogStatus.Text = scan.Files.Count == 0
                ? $"No supported log files from the last 5 days found in {ServerLogService.LogRoot}."
                : $"Found {scan.MatchedCount:N0} recent log file(s); showing the newest {scan.Files.Count:N0}. Select a file to preview up to 5,000 lines.";
            if (scan.Warnings.Count > 0)
                LogStatus.Text += $" Could not read {scan.Warnings.Count} item(s): {string.Join("; ", scan.Warnings.Take(3))}";
        }
        catch (Exception exception) { LogStatus.Text = $"Log scan failed: {exception.Message}"; }
        finally { SetLogBusy(false); }
    }

    private void LogProgramTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_logsReady || e.Source != LogProgramTabs) return;
        ShowLogGroup();
    }

    private void ShowLogGroup()
    {
        var group = CurrentLogGroup;
        _updatingLogSelection = true;
        try
        {
            LogFiles.ItemsSource = null;
            LogFiles.ItemsSource = group?.Files;
            LogFiles.SelectedItem = group?.Selected;
        }
        finally { _updatingLogSelection = false; }
        UpdateLogPreview();
    }

    private async void LogFiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_logsReady || _updatingLogSelection || _logsBusy || CurrentLogGroup is not { } group ||
            LogFiles.SelectedItem is not ServerLogFile file) return;
        group.Selected = file;
        group.Tail = null;
        UpdateLogPreview();
        SetLogBusy(true);
        LogStatus.Text = $"Reading {file.RelativePath}...";
        try
        {
            group.Tail = await Task.Run(() => _serverLogs.Read(file.FullPath));
            UpdateLogPreview();
        }
        catch (Exception exception) { LogStatus.Text = $"Could not read {file.RelativePath}: {exception.Message}"; }
        finally { SetLogBusy(false); }
    }

    private void LogFilter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_logsReady) UpdateLogPreview();
    }

    private void UpdateLogPreview()
    {
        var group = CurrentLogGroup;
        LogPath.Text = group?.Selected is { } file
            ? $"{file.Name}  |  {file.FullPath}" + (group.Tail?.Truncated == true ? " (latest 5,000 lines)" : "")
            : "Select a log file to view its latest lines.";
        if (group?.Tail is not { } tail)
        {
            LogViewer.Clear();
            return;
        }
        var severity = (LogSeverity.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var time = (LogTime.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var visible = ServerLogService.Filter(tail.Lines, severity, time, DateTime.Now);
        LogViewer.Text = string.Join(Environment.NewLine, visible.Select(line => line.Text));
        LogViewer.CaretIndex = 0;
        LogViewer.ScrollToHome();
        LogStatus.Text = $"Showing {visible.Count:N0} of {tail.Lines.Count:N0} lines; " +
            $"detected {tail.Lines.Count(line => line.Timestamp is not null):N0} timestamps, " +
            $"{tail.Lines.Count(line => line.Severity == "Error"):N0} errors, " +
            $"and {tail.Lines.Count(line => line.Severity == "Warning"):N0} warnings.";
    }

    private void LogFind_Click(object sender, RoutedEventArgs e) => FindLogText();
    private void LogSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        FindLogText();
        e.Handled = true;
    }

    private void FindLogText()
    {
        var query = LogSearch.Text;
        if (query.Length == 0) { LogStatus.Text = "Enter text to find in the displayed log."; return; }
        if (CurrentLogGroup?.Tail is null) { LogStatus.Text = "Select and load a log file first."; return; }
        var start = LogViewer.SelectionStart + LogViewer.SelectionLength;
        var index = LogViewer.Text.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
        if (index < 0 && start > 0) index = LogViewer.Text.IndexOf(query, 0, StringComparison.OrdinalIgnoreCase);
        if (index < 0) { LogStatus.Text = $"'{query}' was not found in the displayed log lines."; return; }
        LogViewer.Focus();
        LogViewer.Select(index, query.Length);
        var line = LogViewer.GetLineIndexFromCharacterIndex(index);
        LogViewer.ScrollToLine(line);
        LogStatus.Text = $"Found '{query}' on displayed line {line + 1:N0}.";
    }
}
