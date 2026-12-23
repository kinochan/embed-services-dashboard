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
    private bool _isMonitoring = true;
    private bool _hasStatus;
    private ServiceResourceMetrics? _metrics;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name => definition.Name;
    public string DisplayName => definition.DisplayName;
    public string Group => definition.Group;
    public bool MonitorOnly => definition.MonitorOnly;
    public bool CanRestart => !MonitorOnly && IsInstalled && !IsBusy;
    public bool CanToggleMonitoring => _hasStatus && IsInstalled;
    public bool HasStatus => _hasStatus;
    public bool MonitoringRequested => _isMonitoring;
    public int MonitoringVersion { get; private set; }
    public string ResourceUsage => _metrics is null
        ? "CPU --  MEM --  I/O R/W --"
        : $"CPU {FormatMetric(_metrics.CpuPercent, "N1", "%")}  " +
          $"MEM {FormatMetric(_metrics.MemoryMb, "N1", " MB")}  " +
          $"I/O R/W {FormatMetric(_metrics.ReadMbPerSecond, "N2", "")}/" +
          $"{FormatMetric(_metrics.WriteMbPerSecond, "N2", "")} MB/s";
    public string ResourceUsageTooltip =>
        "Process-level metrics: CPU is a share of total system capacity; memory is working set. " +
        "I/O includes file, network and device transfers. Services sharing a process show the same values." +
        (_metrics?.ProcessId is uint processId ? $"\nProcess ID: {processId}" : "") +
        (_metrics?.Note is { Length: > 0 } note ? $"\n{note}" : _metrics is null ? "\nMetrics unavailable." : "");

    public bool IsMonitoring
    {
        get => _isMonitoring && (!_hasStatus || IsInstalled);
        set
        {
            if (SetField(ref _isMonitoring, value, nameof(MonitoringRequested)))
            {
                MonitoringVersion++;
                OnPropertyChanged(nameof(IsMonitoring));
                Status = _hasStatus && !IsInstalled ? "Not installed" : value ? "Checking" : "Monitoring off";
                Error = null;
                SetMetrics(null);
            }
        }
    }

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
        var wasMonitoring = IsMonitoring;
        _hasStatus = true;
        IsInstalled = snapshot.IsInstalled;
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(CanToggleMonitoring));
        if (wasMonitoring != IsMonitoring)
        {
            OnPropertyChanged(nameof(IsMonitoring));
        }

        if (!snapshot.IsInstalled)
        {
            Status = "Not installed";
            Error = null;
        }
        else if (IsMonitoring)
        {
            Status = snapshot.Status;
            Error = snapshot.Error;
        }
        else
        {
            Status = "Monitoring off";
            Error = null;
        }

        SetMetrics(IsMonitoring && snapshot.Status == "Running" ? snapshot.Metrics : null);
    }

    private void SetMetrics(ServiceResourceMetrics? metrics)
    {
        if (SetField(ref _metrics, metrics, nameof(ResourceUsage)))
        {
            OnPropertyChanged(nameof(ResourceUsageTooltip));
        }
    }

    private static string FormatMetric(double? value, string format, string suffix) =>
        value is double number ? number.ToString(format) + suffix : "--";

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
