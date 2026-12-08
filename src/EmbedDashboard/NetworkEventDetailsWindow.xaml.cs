using System.Windows;
using System.Windows.Controls;
using EmbedDashboard.Services;

namespace EmbedDashboard;

public partial class NetworkEventDetailsWindow : Window
{
    public NetworkEventDetailsWindow(UnifiLogEvent logEvent)
    {
        InitializeComponent();
        EventNameText.Text = logEvent.Name;
        var eventColor = GetEventColorResource(logEvent.Name);
        if (eventColor is not null)
            EventNameText.SetResourceReference(TextBlock.ForegroundProperty, eventColor);

        var cefFields = UnifiEventParser.GetReadableCefFields(logEvent.RawCef);
        var headerFields = cefFields.Take(7).ToArray();
        var extensionFields = cefFields.Skip(7).ToArray();
        var displayedExtensionFields = new HashSet<int>();
        var lines = new List<string>();

        void Add(string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                lines.Add($"{label}: {value}");
        }

        void AddMapped(string label, string fallback, params string[] aliases)
        {
            foreach (var alias in aliases)
            {
                for (var index = 0; index < extensionFields.Length; index++)
                {
                    if (displayedExtensionFields.Contains(index) ||
                        !extensionFields[index].Key.Equals(alias, StringComparison.OrdinalIgnoreCase))
                        continue;

                    displayedExtensionFields.Add(index);
                    var value = string.IsNullOrWhiteSpace(fallback) ? extensionFields[index].Value : fallback;
                    Add(label, value);
                    return;
                }
            }

            Add(label, fallback);
        }

        Add("Received (local)", logEvent.ReceivedAt.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        AddMapped("MAC", logEvent.ClientMac, "UNIFIclientMac");
        AddMapped("Alias", "", "UNIFIclientAlias", "clientAlias", "alias");
        AddMapped("Hostname", "", "UNIFIclientHostname", "clientHostname");
        AddMapped("IP", logEvent.ClientIp, "UNIFIclientIp");
        AddMapped("AP Connected", logEvent.AccessPoint,
            "UNIFIconnectedToDeviceName", "UNIFIlastConnectedToDeviceName", "UNIFIdeviceName");
        AddMapped("Signal", logEvent.Signal, "UNIFIWiFiRssi", "UNIFIlastConnectedToWiFiRssi");
        AddMapped("Firmware", "", "UNIFIdeviceFirmware", "UNIFIfirmware", "deviceFirmware", "firmware");
        AddMapped("Channel", "", "UNIFIchannel", "channel");
        AddMapped("Channel width", "", "UNIFIchannelWidth", "UNIFIchannelWidthMHz", "channelWidth", "channelWidthMHz");
        AddMapped("WiFi Name", "", "UNIFIwifiName", "UNIFIssid", "wifiName", "ssid");
        AddMapped("Network Name", "", "UNIFInetworkName", "networkName");
        AddMapped("Network Subnet", "", "UNIFInetworkSubnet", "networkSubnet", "subnet");
        AddMapped("Network VLAN ID", "", "UNIFInetworkVlanId", "UNIFIvlanId", "networkVlanId", "vlanId" ,"UNIFInetworkVlan", "UNIFIvlan", "networkVlan", "vlan");
        AddMapped("Details", logEvent.Message, "msg");
        AddMapped("Reason", logEvent.Reason, "reason");

        if (headerFields.Length == 7)
        {
            lines.Add("");
            lines.Add("CEF header:");
            Add(headerFields[0].Key, headerFields[0].Value);
            Add(headerFields[1].Key, headerFields[1].Value);
            Add(headerFields[2].Key, headerFields[2].Value);
            Add(headerFields[3].Key, headerFields[3].Value);
            Add(headerFields[4].Key, headerFields[4].Value);
            Add(headerFields[6].Key, headerFields[6].Value);
        }

        var additionalFields = extensionFields
            .Where((_, index) => !displayedExtensionFields.Contains(index))
            .ToArray();
        if (additionalFields.Length > 0)
        {
            lines.Add("");
            lines.Add("Additional CEF fields:");
            lines.AddRange(additionalFields.Select(field => $"{field.Key}: {field.Value}"));
        }

        EventDetailsText.Text = lines.Count > 0
            ? string.Join(Environment.NewLine, lines)
            : "No event details are available.";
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
