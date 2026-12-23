using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class NetworkEventDetailsWindow : Window
{
    public NetworkEventDetailsWindow(UnifiLogEvent logEvent,
        IReadOnlyCollection<UnifiLogEvent>? cefEvents = null,
        IReadOnlyCollection<UnifiApLogEvent>? apEvents = null, string accessPointIp = "")
    {
        InitializeComponent();
        EventNameText.Text = logEvent.Name;
        var eventColor = GetEventColorResource(logEvent.Name);
        if (eventColor is not null)
            EventNameText.SetResourceReference(TextBlock.ForegroundProperty, eventColor);

        EventDetailsText.Text = UnifiEventDetailsFormatter.Format(logEvent, cefEvents, apEvents, accessPointIp);
        EventDetailsText.ScrollToHome();
        CefText.Text = logEvent.RawCef;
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
