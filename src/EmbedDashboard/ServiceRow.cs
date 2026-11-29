using System.ComponentModel;
using System.Runtime.CompilerServices;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public sealed class ServiceRow(ServiceDefinition definition) : INotifyPropertyChanged
{
    private string _status = "Checking";
    private string? _error;
    private bool _isInstalled;
    private bool _isBusy;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name => definition.Name;
    public string DisplayName => definition.DisplayName;
    public string Group => definition.Group;
    public bool MonitorOnly => definition.MonitorOnly;
    public bool CanRestart => !MonitorOnly && IsInstalled && !IsBusy;

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    public string? Error
    {
        get => _error;
        private set => SetField(ref _error, value);
    }

    public bool IsInstalled
    {
        get => _isInstalled;
        private set
        {
            if (SetField(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(CanRestart));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanRestart));
            }
        }
    }

    public void Update(ServiceSnapshot snapshot)
    {
        Status = snapshot.Status;
        IsInstalled = snapshot.IsInstalled;
        Error = snapshot.Error;
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
