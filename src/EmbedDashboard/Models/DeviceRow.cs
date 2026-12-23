using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EmbedDashboard.Models;

public sealed class DeviceRow(string name, string lastKnownIp, string lastSeen) : INotifyPropertyChanged
{
    private string _status = "Not checked";
    private string _currentIp = "";
    private string _lastKnownIp = lastKnownIp;
    private string _lastSeen = lastSeen;
    private string _detail = "";

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name { get; } = name;
    public string Status { get => _status; set => Set(ref _status, value); }
    public string CurrentIp { get => _currentIp; set => Set(ref _currentIp, value); }
    public string LastKnownIp { get => _lastKnownIp; set => Set(ref _lastKnownIp, value); }
    public string LastSeen { get => _lastSeen; set => Set(ref _lastSeen, value); }
    public string Detail { get => _detail; set => Set(ref _detail, value); }
    public string Target => CurrentIp.Length > 0 ? CurrentIp : LastKnownIp.Length > 0 ? LastKnownIp : Name;

    private void Set(ref string field, string value, [CallerMemberName] string? property = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
