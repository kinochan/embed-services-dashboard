using System.Diagnostics;
using System.Reflection;
using System.Windows;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class MainWindow
{
    private readonly SupportSnapshotService _supportSnapshotService = new();
    private bool _supportSnapshotBusy;

    private static string DashboardVersion =>
        typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? throw new InvalidOperationException("Dashboard version metadata is missing.");

    public string DashboardTitle => $"EMBED Services Dashboard v{DashboardVersion}";

    private async void SupportSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (_supportSnapshotBusy) return;
        if (_deviceSettingsFailed)
        {
            StatusText.Text = "Could not create support snapshot: device and snapshot settings must load first.";
            return;
        }

        var databaseVersion = !string.IsNullOrWhiteSpace(_sqlInfo?.DatabaseFullVersion)
            ? _sqlInfo.DatabaseFullVersion
            : !string.IsNullOrWhiteSpace(_sqlInfo?.DatabaseVersion) ? _sqlInfo.DatabaseVersion : "Not loaded";
        var data = new SupportSnapshotData(
            DashboardVersion,
            _sqlSettings.Server,
            databaseVersion,
            Services.Select(row => new SupportServiceRow(
                row.DisplayName, row.Name, row.Group, row.Status,
                !row.HasStatus ? "Not checked" : !row.IsInstalled ? "Off (not installed)" :
                    row.IsMonitoring ? "On" : "Off (user)", row.Error ?? "")).ToArray(),
            HistoryEntries.ToArray(),
            DeviceRows.Select(row => new SupportDeviceRow(
                row.Name, row.Status, row.CurrentIp, row.LastKnownIp, row.LastSeen, row.Detail)).ToArray());
        var keepCount = _deviceSettings.Snapshot.KeepCount;
        var maxAgeDays = _deviceSettings.Snapshot.MaxAgeDays;
        _supportSnapshotBusy = true;
        SupportSnapshotButton.IsEnabled = false;
        StatusText.Text = "Building support snapshot...";
        try
        {
            var result = await Task.Run(() => _supportSnapshotService.Create(data, keepCount, maxAgeDays));
            var warnings = result.Warnings.ToList();
            try { Clipboard.SetText(result.Path); }
            catch (Exception exception) { warnings.Add($"Could not copy the path: {exception.Message}"); }
            try
            {
                var start = new ProcessStartInfo("explorer.exe", $"/select,\"{result.Path}\"") { UseShellExecute = true };
                Process.Start(start);
            }
            catch (Exception exception) { warnings.Add($"Could not open the snapshot location: {exception.Message}"); }

            var warningText = warnings.Count > 0 ? $" Warnings: {string.Join("; ", warnings)}" : "";
            StatusText.Text = $"Support snapshot saved: {result.Path}.{warningText}";
        }
        catch (Exception exception)
        {
            StatusText.Text = $"Could not create support snapshot: {exception.Message}";
        }
        finally
        {
            _supportSnapshotBusy = false;
            SupportSnapshotButton.IsEnabled = true;
        }
    }
}
