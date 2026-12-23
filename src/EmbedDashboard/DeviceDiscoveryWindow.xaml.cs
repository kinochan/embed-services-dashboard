using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public sealed class DiscoveryRow(DiscoveredDevice device, bool reader, bool readerListAvailable)
{
    public bool Selected { get; set; }
    public string Name => string.IsNullOrEmpty(device.HostName) ? "(no name)" : device.HostName;
    public string HostName => device.HostName;
    public string Ip => device.Ip;
    public bool RdpOpen => device.RdpOpen;
    public string Rdp => RdpOpen ? "Open" : "Closed";
    public bool Reader => reader;
    public string Note => reader ? "GURU reader / cash device" :
        !readerListAvailable ? "Reader/cash list unavailable" :
        !RdpOpen ? "Remote Desktop closed" : "";
}

public partial class DeviceDiscoveryWindow : Window
{
    private readonly DeviceDiscoveryService _discovery = new();
    private readonly ReaderDashboardService _readerService = new();
    private readonly string _sqlServer;
    private readonly Func<DiscoveryRow, bool> _known;
    private readonly Action<IReadOnlyList<DiscoveryRow>> _add;
    private readonly Action<IReadOnlyList<DiscoveryRow>> _ignore;
    private readonly Action<bool> _saveAutoAdd;
    private List<DiscoveryRow> _rows = [];
    private bool _ready;
    private bool _closed;

    public DeviceDiscoveryWindow(string sqlServer, bool autoAdd, Func<DiscoveryRow, bool> known,
        Action<IReadOnlyList<DiscoveryRow>> add, Action<IReadOnlyList<DiscoveryRow>> ignore, Action<bool> saveAutoAdd)
    {
        InitializeComponent();
        _sqlServer = sqlServer;
        _known = known;
        _add = add;
        _ignore = ignore;
        _saveAutoAdd = saveAutoAdd;
        AutoAdd.IsChecked = autoAdd;
        StatusText.Text = "Scan to find devices. Automatic adding requires a successfully loaded reader/cash list.";
        _ready = true;
        Closed += (_, _) => _closed = true;
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        StatusText.Text = "Scanning local networks and checking the reader list...";
        try
        {
            var scanTask = _discovery.ScanAsync();
            var readerTask = Task.Run(() => _readerService.ReadDiscoveryIps(_sqlServer));
            IReadOnlySet<string>? readerIps = null;
            string? readerError = null;
            try { readerIps = await readerTask; }
            catch (Exception exception) { readerError = exception.Message; }
            var result = await scanTask;
            if (_closed) return;
            _rows = result.Devices.Select(device => new DiscoveryRow(device, readerIps?.Contains(device.Ip) == true, readerIps is not null)).ToList();
            var note = readerError is not null ? $" Reader/cash list unavailable: {readerError}. Automatic adding skipped." :
                $" Checked {readerIps!.Count} reader/cash IP(s).";
            if (result.Truncated) note += " Scan limited to 1,020 addresses.";
            StatusText.Text = $"Scanned {string.Join(", ", result.Networks)}; found {_rows.Count} responding.{note}";
            if (readerIps is not null && AutoAdd.IsChecked == true)
            {
                var additions = _rows.Where(row => row.RdpOpen && !row.Reader && !_known(row)).ToArray();
                if (additions.Length > 0) { _add(additions); StatusText.Text += $" Added {additions.Length} device(s)."; }
            }
            RefreshList();
        }
        catch (Exception exception) { StatusText.Text = $"Discovery failed: {exception.Message}"; }
        finally { ScanButton.IsEnabled = true; }
    }

    private void RefreshList()
    {
        if (!_ready) return;
        var text = SearchInput.Text.Trim();
        DiscoveryGrid.ItemsSource = _rows.Where(row => !_known(row) &&
            (RdpOnly.IsChecked != true || row.RdpOpen) && (HideReaders.IsChecked != true || !row.Reader) &&
            (text.Length == 0 || row.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || row.Ip.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    private void Filter_Click(object sender, RoutedEventArgs e) => RefreshList();
    private void Search_Changed(object sender, TextChangedEventArgs e) => RefreshList();
    private void AutoAdd_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        try { _saveAutoAdd(AutoAdd.IsChecked == true); }
        catch (Exception exception) { StatusText.Text = $"Could not save auto-add preference: {exception.Message}"; AutoAdd.IsChecked = !AutoAdd.IsChecked; }
    }
    private void Add_Click(object sender, RoutedEventArgs e)
    {
        try { _add(DiscoveryGrid.Items.OfType<DiscoveryRow>().Where(row => row.Selected).ToArray()); RefreshList(); }
        catch (Exception exception) { StatusText.Text = $"Could not add devices: {exception.Message}"; }
    }
    private void Ignore_Click(object sender, RoutedEventArgs e)
    {
        try { _ignore(DiscoveryGrid.Items.OfType<DiscoveryRow>().Where(row => row.Selected).ToArray()); RefreshList(); }
        catch (Exception exception) { StatusText.Text = $"Could not ignore devices: {exception.Message}"; }
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
