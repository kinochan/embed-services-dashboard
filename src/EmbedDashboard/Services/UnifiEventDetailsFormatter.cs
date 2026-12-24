namespace EmbedDashboard.Services;

public static class UnifiEventDetailsFormatter
{
    public static string Format(UnifiLogEvent logEvent,
        IReadOnlyCollection<UnifiLogEvent>? cefEvents = null,
        IReadOnlyCollection<UnifiApLogEvent>? apEvents = null, string accessPointIp = "",
        bool showDetailedFields = true, IReadOnlyCollection<UnifiManualSwipeResult>? manualSwipeResults = null)
    {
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

        void Section(string title, Action addFields)
        {
            var start = lines.Count;
            addFields();
            if (lines.Count == start)
                return;
            if (start > 0)
                lines.Insert(start++, "");
            lines.Insert(start, $"{title}:");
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

        Section("Event", () =>
        {
            Add("Name", logEvent.Name);
            Add("Event time (local)", logEvent.EffectiveLocalAt.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            Add("Time source", logEvent.TimeSource);
            if (showDetailedFields)
            {
                Add("Received (local)", logEvent.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"));
                AddMapped("Reported UTC time", "", "UNIFIutcTime");
                AddMapped("Category", "", "UNIFIcategory");
                AddMapped("UniFi console", "", "UNIFIhost");
                if (headerFields.Length != 7)
                    Add("Original syslog prefix", logEvent.SyslogPrefix);
            }
        });
        Section("Client", () =>
        {
            AddMapped("Alias", "", "UNIFIclientAlias", "clientAlias", "alias");
            if (showDetailedFields)
                AddMapped("Hostname", "", "UNIFIclientHostname", "clientHostname");
            AddMapped("MAC", logEvent.ClientMac, "UNIFIclientMac");
            AddMapped("IP", logEvent.ClientIp, "UNIFIclientIp");
        });
        Section("Access point", () =>
        {
            AddMapped("Name", logEvent.AccessPoint,
                "UNIFIconnectedToDeviceName", "UNIFIlastConnectedToDeviceName", "UNIFIdeviceName");
            AddMapped("IP", "", "UNIFIconnectedToDeviceIp", "UNIFIlastConnectedToDeviceIp", "UNIFIdeviceIp");
            if (showDetailedFields)
            {
                AddMapped("MAC", "", "UNIFIconnectedToDeviceMac", "UNIFIlastConnectedToDeviceMac", "UNIFIdeviceMac");
                AddMapped("Model", "", "UNIFIconnectedToDeviceModel", "UNIFIlastConnectedToDeviceModel", "UNIFIdeviceModel");
                AddMapped("Firmware", "", "UNIFIconnectedToDeviceVersion", "UNIFIlastConnectedToDeviceVersion",
                    "UNIFIdeviceFirmware", "UNIFIfirmware", "deviceFirmware", "firmware");
            }
        });
        Section("Wi-Fi", () =>
        {
            AddMapped("Name", "", "UNIFIwifiName", "UNIFIssid", "wifiName", "ssid");
            if (showDetailedFields)
            {
                AddMapped("Band", "", "UNIFIwifiBand");
                AddMapped("Channel", "", "UNIFIwifiChannel", "UNIFIchannel", "channel");
                AddMapped("Channel width", "", "UNIFIwifiChannelWidth", "UNIFIchannelWidth",
                    "UNIFIchannelWidthMHz", "channelWidth", "channelWidthMHz");
            }
            AddMapped("Signal", logEvent.Signal, "UNIFIWiFiRssi", "UNIFIlastConnectedToWiFiRssi");
            if (showDetailedFields)
            {
                AddMapped("Airtime utilization", "", "UNIFIwifiAirtimeUtilization");
                AddMapped("Interference", "", "UNIFIwifiInterference");
            }
        });
        if (showDetailedFields)
        {
            Section("Network", () =>
            {
                AddMapped("Name", "", "UNIFInetworkName", "networkName");
                AddMapped("Subnet", "", "UNIFInetworkSubnet", "networkSubnet", "subnet");
                AddMapped("VLAN ID", "", "UNIFIvlan", "UNIFInetworkVlan", "networkVlan");
            });
        }
        Section("Connection", () =>
        {
            if (showDetailedFields)
            {
                AddMapped("Time connected", "", "UNIFIduration");
                AddMapped("Data downloaded", "", "UNIFIusageDown");
                AddMapped("Data uploaded", "", "UNIFIusageUp");
            }
            AddMapped("Reason", logEvent.DisplayReason, "reason");
            AddMapped("Details", logEvent.Message, "msg");
        });

        if (showDetailedFields && headerFields.Length == 7)
        {
            Section("CEF header", () =>
            {
                Add(headerFields[0].Key, headerFields[0].Value);
                Add(headerFields[1].Key, headerFields[1].Value);
                Add(headerFields[2].Key, headerFields[2].Value);
                Add(headerFields[3].Key, headerFields[3].Value);
                Add(headerFields[4].Key, headerFields[4].Value);
                Add(headerFields[6].Key, headerFields[6].Value);
                Add("Original syslog prefix", logEvent.SyslogPrefix);
            });
        }

        var additionalFields = extensionFields
            .Where((_, index) => !displayedExtensionFields.Contains(index))
            .ToArray();
        if (showDetailedFields && additionalFields.Length > 0)
        {
            lines.Add("");
            lines.Add("Additional CEF fields:");
            lines.AddRange(additionalFields.Select(field => $"{field.Key}: {field.Value}"));
        }

        if (cefEvents is not null && apEvents is not null)
        {
            lines.Add("");
            lines.Add(UnifiDiagnosticTimeline.Format(logEvent, cefEvents, apEvents, accessPointIp,
                showEventMessages: showDetailedFields, manualSwipeResults: manualSwipeResults));
        }
        return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : "No event details are available.";
    }
}
