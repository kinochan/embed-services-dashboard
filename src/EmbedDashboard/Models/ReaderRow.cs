using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EmbedDashboard.Models;

public sealed class ReaderRow(
    string type,
    string description,
    string gameId,
    string readerId,
    string ip,
    string paused,
    string lastComms,
    bool retired,
    string locationId = "",
    string swiperId = "")
    : INotifyPropertyChanged
{
    private string _online = string.IsNullOrWhiteSpace(ip) ? string.Empty : "Checking...";
    private string _unifiStatus = string.Empty;
    private string _unifiAp = string.Empty;
    private string _unifiMac = string.Empty;
    private string _unifiApUptime = string.Empty;
    private string _unifiApRetries = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Type { get; } = type;
    public string Description { get; } = description;
    public string GameId { get; } = gameId;
    public string ReaderId { get; } = readerId;
    public string Ip { get; } = ip;
    public string LocationId { get; } = locationId;
    public string SwiperId { get; } = swiperId;
    public string Paused { get; } = paused;
    public string LastComms { get; } = lastComms;
    public bool Retired { get; } = retired;

    public string Online
    {
        get => _online;
        set => SetField(ref _online, value);
    }

    public string UnifiStatus
    {
        get => _unifiStatus;
        set => SetField(ref _unifiStatus, value);
    }

    public string UnifiAp
    {
        get => _unifiAp;
        set => SetField(ref _unifiAp, value);
    }

    public string UnifiMac
    {
        get => _unifiMac;
        set => SetField(ref _unifiMac, value);
    }

    public string UnifiApUptime
    {
        get => _unifiApUptime;
        set => SetField(ref _unifiApUptime, value);
    }

    public string UnifiApRetries
    {
        get => _unifiApRetries;
        set => SetField(ref _unifiApRetries, value);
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
