using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class NetworkEventDetailsWindow : Window
{
    private readonly UnifiLogEvent _logEvent;
    private readonly IReadOnlyCollection<UnifiLogEvent>? _cefEvents;
    private readonly IReadOnlyCollection<UnifiApLogEvent>? _apEvents;
    private readonly string _accessPointIp;
    private readonly IReadOnlyCollection<UnifiManualSwipeResult> _manualSwipeResults;
    private readonly Func<UnifiLogEvent, (bool Success, string Message)>? _recordSwipe;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(10) };

    public NetworkEventDetailsWindow(UnifiLogEvent logEvent,
        IReadOnlyCollection<UnifiLogEvent>? cefEvents = null,
        IReadOnlyCollection<UnifiApLogEvent>? apEvents = null, string accessPointIp = "",
        IReadOnlyCollection<UnifiManualSwipeResult>? manualSwipeResults = null,
        Func<UnifiLogEvent, (bool Success, string Message)>? recordSwipe = null)
    {
        _logEvent = logEvent;
        _cefEvents = cefEvents;
        _apEvents = apEvents;
        _accessPointIp = accessPointIp;
        _manualSwipeResults = manualSwipeResults ?? [];
        _recordSwipe = recordSwipe;
        InitializeComponent();
        ShowFullEventDetails.Checked += ShowFullEventDetails_Changed;
        ShowFullEventDetails.Unchecked += ShowFullEventDetails_Changed;
        EventNameText.Text = logEvent.Name;
        var eventColor = GetEventColorResource(logEvent.Name);
        if (eventColor is not null)
            EventNameText.SetResourceReference(TextBlock.ForegroundProperty, eventColor);

        RecordSwipeButton.Visibility = _recordSwipe is not null &&
            _logEvent.Name.Equals("WiFi Client Disconnected", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible : Visibility.Collapsed;
        RecordSwipeButton.ToolTip = "Only record a successful card swipe you personally tested after this disconnect.";
        UpdateEventDetails();
        CefText.Text = logEvent.RawCef;
        _refreshTimer.Tick += (_, _) => UpdateEventDetails();
        _refreshTimer.Start();
        Closed += (_, _) => _refreshTimer.Stop();
    }

    private void ShowFullEventDetails_Changed(object sender, RoutedEventArgs e) => UpdateEventDetails();

    private void UpdateEventDetails()
    {
        RecordSwipeButton.IsEnabled = _recordSwipe is not null && UnifiRecoveryAssessment.CanRecordSwipe(_logEvent, DateTimeOffset.Now);
        if (RecordSwipeButton.Visibility == Visibility.Visible && !RecordSwipeButton.IsEnabled)
            ManualSwipeStatus.Text = "Recording requires a valid client MAC, original CEF, and a nonfuture event time.";
        var text = UnifiEventDetailsFormatter.Format(_logEvent, _cefEvents, _apEvents,
            _accessPointIp, ShowFullEventDetails.IsChecked == true, _manualSwipeResults);
        if (EventDetailsText.Text == text)
            return;
        var offset = EventDetailsText.VerticalOffset;
        EventDetailsText.Text = text;
        EventDetailsText.ScrollToVerticalOffset(offset);
    }

    private void RecordSwipe_Click(object sender, RoutedEventArgs e)
    {
        if (_recordSwipe is null)
            return;
        if (MessageBox.Show(this,
                "Did you personally test a card swipe successfully after this disconnect? The current time will be recorded.",
                "Record manual swipe", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var result = _recordSwipe(_logEvent);
        ManualSwipeStatus.Text = result.Message;
        if (result.Success)
            UpdateEventDetails();
    }

    private static string? GetEventColorResource(string eventName)
    {
        if (eventName.Contains("disconnect", StringComparison.OrdinalIgnoreCase))
            return "StoppedColor";
        if (eventName.Contains("roam", StringComparison.OrdinalIgnoreCase))
            return "Accent";
        if (eventName.Contains("connect", StringComparison.OrdinalIgnoreCase))
            return "RunningColor";
        return null;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
