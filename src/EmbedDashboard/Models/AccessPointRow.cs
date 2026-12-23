using System.ComponentModel;
using System.Net;
using System.Runtime.CompilerServices;

namespace EmbedDashboard.Models;

public sealed class AccessPointRow(
    string ip, string name, string lastSeen, string status = "Not checked", bool isManuallyAdded = false)
    : INotifyPropertyChanged
{
    private string _name = name;
    private string _status = status;
    private string _ping = string.Empty;
    private string _lastSeen = lastSeen;
    private string _since = string.Empty;
    private UnifiAccessPointInfo? _unifi;
    private string _unifiMatch = "Not checked";

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Ip { get; } = ip;
    public bool IsManuallyAdded { get; } = isManuallyAdded;
    public string SortKey => string.Join("", IPAddress.Parse(Ip).GetAddressBytes().Select(value => value.ToString("D3")));

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public string Status
    {
        get => _status;
        set => SetField(ref _status, value);
    }

    public string Ping
    {
        get => _ping;
        set => SetField(ref _ping, value);
    }

    public string LastSeen
    {
        get => _lastSeen;
        set => SetField(ref _lastSeen, value);
    }

    public string Since
    {
        get => _since;
        set => SetField(ref _since, value);
    }

    public UnifiAccessPointInfo? Unifi
    {
        get => _unifi;
        set
        {
            if (_unifi == value) return;
            _unifi = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Unifi)));
        }
    }

    public string UnifiMatch
    {
        get => _unifiMatch;
        set => SetField(ref _unifiMatch, value);
    }

    private void SetField(ref string field, string value, [CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
