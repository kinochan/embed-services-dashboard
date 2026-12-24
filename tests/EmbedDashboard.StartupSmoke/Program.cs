using System.Windows;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using System.Net;
using System.Net.Sockets;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;
using EmbedDashboard;
using EmbedDashboard.Models;
using EmbedDashboard.Services;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var application = new App();
        application.InitializeComponent();
        var networkSettingsPath = Path.Combine(Path.GetTempPath(), $"EmbedDashboard-network-{Guid.NewGuid():N}.json");
        var networkSettingsStore = new NetworkCollectionSettingsStore(networkSettingsPath);
        var networkHistoryPath = Path.Combine(Path.GetTempPath(), $"EmbedDashboard-events-{Guid.NewGuid():N}.json");
        var networkHistoryStore = new NetworkEventHistoryStore(networkHistoryPath);
        var window = new MainWindow(new ServiceMonitoringSettingsStore(), networkSettingsStore, networkHistoryStore);

        if (args.Length == 2 && args[0] == "--service-resources-live")
        {
            var sampler = new ServiceResourceSampler();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { args[1] };
            var first = sampler.Collect(names)[args[1]];
            Thread.Sleep(1000);
            var second = sampler.Collect(names)[args[1]];
            if (first.ProcessId is null || first.MemoryMb is null ||
                second.ProcessId != first.ProcessId || second.CpuPercent is null ||
                second.ReadMbPerSecond is null || second.WriteMbPerSecond is null)
                throw new InvalidOperationException($"Could not sample service process metrics: {first.Note}; {second.Note}");
            window.Close();
            Console.WriteLine("Live service process sampling passed.");
            return;
        }

        if (args.Contains("--icon-only"))
        {
            CheckWindowIcon(window);
            window.Close();
            Console.WriteLine("Window icon smoke test passed.");
            return;
        }

        if (args.Contains("--sql-maintenance-only"))
        {
            CheckSqlMaintenanceSettings(window);
            window.Close();
            Console.WriteLine("SQL maintenance settings smoke test passed.");
            return;
        }

        if (args.Contains("--services-only"))
        {
            CheckServiceMonitoring();
            CheckServiceResourceMetrics();
            window.Close();
            Console.WriteLine("Service monitoring and control smoke test passed.");
            return;
        }

        if (args.Contains("--access-points-only"))
        {
            CheckAccessPointUnifiRange(window);
            CheckAccessPointHostnameFilter(window);
            CheckAccessPointDetails(window);
            window.Close();
            Console.WriteLine("Access point UniFi details smoke test passed.");
            return;
        }

        if (args.Contains("--readers-only"))
        {
            CheckReaderPingSummary(window);
            CheckReaderDetails(window);
            window.Close();
            Console.WriteLine("Reader row actions smoke test passed.");
            return;
        }

        if (args.Contains("--network-diagnostics-only"))
        {
            try
            {
                CheckNetworkDiagnostics(window, networkSettingsStore, networkSettingsPath, networkHistoryStore, networkHistoryPath);
                Console.WriteLine("Network diagnostics listener smoke test passed.");
            }
            finally
            {
                window.Close();
                application.Shutdown();
                File.Delete(networkSettingsPath);
                File.Delete(networkHistoryPath);
                File.Delete(networkHistoryPath + ".lock");
            }
            return;
        }

        if (args.Contains("--support-snapshot-only"))
        {
            CheckSupportSnapshot(window);
            window.Close();
            Console.WriteLine("Support snapshot smoke test passed.");
            return;
        }

        if (args.Contains("--branding-only"))
        {
            CheckBranding(window);
            CheckSupportSnapshotArchive();
            window.Close();
            Console.WriteLine("Dashboard branding smoke test passed.");
            return;
        }

        static void CheckNetworkDiagnostics(MainWindow window, NetworkCollectionSettingsStore settingsStore, string settingsPath,
            NetworkEventHistoryStore historyStore, string historyPath)
        {
            CheckApSshLogin();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var tabs = (TabControl)window.FindName("DashboardTabs");
            var tabNames = tabs.Items.OfType<TabItem>().Select(tab => tab.Header?.ToString()).ToArray();
            if (Array.IndexOf(tabNames, "Network Diagnostics") != Array.IndexOf(tabNames, "Readers") + 1)
                throw new InvalidOperationException("Network Diagnostics must follow Readers.");

            tabs.SelectedIndex = Array.IndexOf(tabNames, "Network Diagnostics");
            window.Show();
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (window.FindName("NetworkReadersGrid") is not null ||
                window.FindName("NetworkAccessPointsGrid") is not null)
                throw new InvalidOperationException("Network Diagnostics must not duplicate reader or AP grids.");
            var bind = (TextBox)window.FindName("NetworkBindInput");
            var sender = (TextBox)window.FindName("NetworkSenderInput");
            var portInput = (TextBox)window.FindName("NetworkPortInput");
            var start = (Button)window.FindName("NetworkStartButton");
            var stop = (Button)window.FindName("NetworkStopButton");
            var firewall = (Button)window.FindName("NetworkFirewallButton");
            var firewallStatus = (TextBlock)window.FindName("NetworkFirewallStatus");
            var timeline = (DataGrid)window.FindName("NetworkTimelineGrid");
            var status = (TextBlock)window.FindName("NetworkCollectionStatus");
            var indicator = (StackPanel)window.FindName("NetworkCollectionIndicator");
            var light = (System.Windows.Shapes.Ellipse)window.FindName("NetworkCollectionLight");
            var state = (TextBlock)window.FindName("NetworkCollectionState");
            var collectionDetails = (TextBlock)window.FindName("NetworkCollectionDetails");
            if (state.Text != "Stopped" || status.Visibility != Visibility.Collapsed ||
                !collectionDetails.Text.Contains("No current collection coverage") ||
                System.Windows.Automation.AutomationProperties.GetName(indicator) != "Log collection: Stopped")
                throw new InvalidOperationException("Stopped collection must show an accessible red indicator and retain details.");
            AssertBrush(light.Fill, "StoppedColor", "Stopped collection indicator");
            if (firewallStatus.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Empty optional status messages should not occupy space.");
            using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            var port = ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
            probe.Close();
            bind.Text = "127.0.0.1";
            sender.Text = "invalid";
            portInput.Text = "5514";
            firewall.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!firewallStatus.Text.Contains("unicast"))
                throw new InvalidOperationException("Invalid firewall inputs must be rejected before confirmation.");
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (state.Text != "Stopped" || status.Visibility != Visibility.Visible ||
                !status.Text.Contains("valid local bind IPv4"))
                throw new InvalidOperationException("Invalid collection settings must remain visibly reported.");
            sender.Text = "127.0.0.2";
            portInput.Text = port.ToString();
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!stop.IsEnabled)
                throw new InvalidOperationException($"Could not start test listener: {status.Text}");
            if (state.Text != "Listening" || status.Visibility != Visibility.Collapsed ||
                !collectionDetails.Text.Contains("not guarantee packets are arriving") ||
                System.Windows.Automation.AutomationProperties.GetName(indicator) != "Log collection: Listening" ||
                !System.Windows.Automation.AutomationProperties.GetHelpText(indicator).Contains("retained"))
                throw new InvalidOperationException("Listening indicator must expose collection details and packet-delivery limitations.");
            var initialTheme = (DashboardTheme)((ComboBox)window.FindName("ThemeSelector")).SelectedIndex;
            foreach (var theme in new[] { DashboardTheme.Light, DashboardTheme.Dark })
            {
                ThemeManager.Apply(Application.Current, theme);
                AssertBrush(light.Fill, "RunningColor", "Listening collection indicator");
            }
            ThemeManager.Apply(Application.Current, initialTheme);

            using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            const string message = "CEF:0|Ubiquiti|UniFi Network|9.3|401|WiFi Client Disconnected|2|UNIFIclientMac=0a:be:db:c8:0d:81 msg=Reader disconnected";
            var bytes = Encoding.UTF8.GetBytes(message);
            client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (timeline.Items.Count != 0)
                throw new InvalidOperationException("Listener accepted an unexpected sender.");
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (!start.IsEnabled)
                throw new InvalidOperationException("Listener did not stop.");
            if (state.Text != "Stopped" || status.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Stopping collection must restore the compact stopped indicator.");
            AssertBrush(light.Fill, "StoppedColor", "Stopped collection indicator");

            sender.Text = "127.0.0.1";
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(250));
            if (timeline.Items.Count != 1)
                throw new InvalidOperationException($"Expected one accepted event, got {timeline.Items.Count}: {status.Text}");
            if (timeline.Items[0] is not UnifiLogEvent receivedEvent || receivedEvent.RawCef != message ||
                !timeline.Columns.OfType<DataGridTextColumn>().Any(column =>
                    column.Header?.ToString() == "CEF log" &&
                    column.Binding is System.Windows.Data.Binding binding && binding.Path.Path == "RawCef"))
                throw new InvalidOperationException("The timeline must expose the full received CEF event.");
            timeline.UpdateLayout();
            var eventRow = timeline.ItemContainerGenerator.ContainerFromItem(receivedEvent) as DataGridRow
                ?? throw new InvalidOperationException("Timeline event row was not rendered.");
            eventRow.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent
            });
            var detailsWindow = Application.Current.Windows.OfType<NetworkEventDetailsWindow>().Single();
            var details = (TextBox)detailsWindow.FindName("EventDetailsText");
            var cefDetails = (TextBox)detailsWindow.FindName("CefText");
            if (!details.IsReadOnly || !cefDetails.IsReadOnly ||
                !details.Text.Contains(receivedEvent.Name) ||
                !details.Text.Contains(receivedEvent.ClientMac) ||
                !details.Text.Contains(receivedEvent.Message) ||
                cefDetails.Text != message)
                throw new InvalidOperationException("Double-click details must show the selected event and full CEF text.");
            ((Button)detailsWindow.FindName("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Application.Current.Windows.OfType<NetworkEventDetailsWindow>().Any())
                throw new InvalidOperationException("Event details window did not close.");
            const string detailedMessage =
                "CEF:0|Ubiquiti|UniFi Network|11.1.65|401|WiFi Client Disconnected|2|" +
                "UNIFIcategory=Client Devices UNIFIhost=Example Console " +
                "UNIFIlastConnectedToDeviceName=Games AP UNIFIlastConnectedToDeviceIp=10.0.0.2 " +
                "UNIFIlastConnectedToDeviceMac=00:11:22:33:44:55 UNIFIlastConnectedToDeviceModel=U6-Pro " +
                "UNIFIlastConnectedToDeviceVersion=8.8.16 UNIFIclientAlias=Example Reader " +
                "UNIFIclientHostname=STS001 UNIFIclientIp=10.0.0.23 UNIFIclientMac=AA:BB:CC:DD:EE:FF " +
                "UNIFIwifiChannel=6 UNIFIwifiChannelWidth=20 UNIFIwifiName=ExampleWiFi UNIFIwifiBand=ng " +
                "UNIFIwifiAirtimeUtilization=23 UNIFIwifiInterference=13 UNIFIlastConnectedToWiFiRssi=-65 " +
                "UNIFIduration=12m 34s UNIFIusageDown=12.34 KB UNIFIusageUp=56.78 KB " +
                "UNIFInetworkName=Example VLAN UNIFInetworkSubnet=10.0.0.0/24 UNIFInetworkVlan=20 " +
                "UNIFIutcTime=2026-12-23T21:23:22.123Z UNIFIfutureField=preserved msg=Reader disconnected";
            if (!UnifiEventParser.TryParse(detailedMessage,
                    new DateTimeOffset(2026, 12, 23, 21, 24, 0, TimeSpan.Zero), out var detailedEvent) ||
                detailedEvent is null)
                throw new InvalidOperationException("Could not parse detailed CEF event.");
            var formattedWindow = new NetworkEventDetailsWindow(detailedEvent);
            try
            {
                var formattedText = (TextBox)formattedWindow.FindName("EventDetailsText");
                var showAllFields = (CheckBox)formattedWindow.FindName("ShowFullEventDetails");
                if (showAllFields.IsChecked != false || formattedText.Text.Contains("CEF header:") ||
                    !formattedText.Text.Contains("Alias: Example Reader"))
                    throw new InvalidOperationException("Event details must open with a concise view.");
                showAllFields.IsChecked = true;
                var formatted = formattedText.Text;
                var expectedLines = new[]
                {
                    "Event:", "Client:", "Alias: Example Reader", "Hostname: STS001",
                    "MAC: AA:BB:CC:DD:EE:FF", "Access point:", "Name: Games AP", "IP: 10.0.0.2",
                    "Model: U6-Pro", "Firmware: 8.8.16", "Wi-Fi:", "Channel: 6",
                    "Channel width: 20", "Signal: -65", "Airtime utilization: 23", "Interference: 13",
                    "Network:", "VLAN ID: 20", "Time connected: 12m 34s", "Data downloaded: 12.34 KB",
                    "Data uploaded: 56.78 KB", "Reported UTC time: 2026-12-23T21:23:22.123Z",
                    "UNIFIfutureField: preserved", "Details: Reader disconnected"
                };
                if (expectedLines.Any(line => !formatted.Contains(line)) ||
                    formatted.Contains("UNIFIwifiChannel:") ||
                    ((TextBox)formattedWindow.FindName("CefText")).Text != detailedMessage)
                    throw new InvalidOperationException("CEF details must show readable fields without losing unknown fields or raw CEF.");
                showAllFields.IsChecked = false;
                if (formattedText.Text.Contains("CEF header:") || !formattedText.Text.Contains("Details: Reader disconnected"))
                    throw new InvalidOperationException("Turning off full event details must restore the concise view.");
            }
            finally { formattedWindow.Close(); }
            timeline.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent
            });
            if (Application.Current.Windows.OfType<NetworkEventDetailsWindow>().Any())
                throw new InvalidOperationException("Double-clicking outside an event row must not open details.");
            var filter = (TextBox)window.FindName("NetworkEventFilter");
            filter.Text = "not in event";
            if (timeline.Items.Count != 0)
                throw new InvalidOperationException("Timeline filter did not hide unrelated events.");
            filter.Text = "c8:0d:81";
            if (timeline.Items.Count != 1)
                throw new InvalidOperationException("Timeline filter did not find the client MAC.");
            filter.Text = "UNIFIclientMac";
            if (timeline.Items.Count != 1)
                throw new InvalidOperationException("Timeline filter did not search the raw CEF event.");
            filter.Clear();
            var events = (System.Collections.ObjectModel.ObservableCollection<UnifiLogEvent>)typeof(MainWindow)
                .GetField("_networkEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            var knownReader = new ReaderRow("STS", "Test", "1", "filter1", "198.18.6.1", "No", "", false)
                { UnifiMac = "0A:BE:DB:C8:0D:81" };
            var fallbackReader = new ReaderRow("STS", "Test", "2", "filter2", "198.18.6.2", "No", "", false);
            var listedAp = new AccessPointRow("198.18.6.3", "Filter Test AP", "");
            window.ReaderRows.Add(knownReader);
            window.ReaderRows.Add(fallbackReader);
            window.AccessPointRows.Add(listedAp);
            UnifiLogEvent AddEvent(string name, string extension)
            {
                var raw = $"CEF:0|Ubiquiti|UniFi Network|9.3|1|{name}|2|{extension}";
                if (!UnifiEventParser.TryParse(raw, DateTimeOffset.Now, out var item) || item is null)
                    throw new InvalidOperationException("Could not parse filter test event.");
                events.Insert(0, item);
                return item;
            }
            var fallbackEvent = AddEvent("WiFi Client Connected",
                "UNIFIclientMac=02:00:00:00:00:02 UNIFIclientIp=198.18.6.2");
            var conflictingEvent = AddEvent("WiFi Client Connected",
                "UNIFIclientMac=02:00:00:00:00:03 UNIFIclientIp=198.18.6.1");
            var otherClientEvent = AddEvent("WiFi Client Connected",
                "UNIFIclientMac=02:00:00:00:00:04 UNIFIclientIp=198.18.6.4 UNIFIdeviceIp=198.18.6.3 UNIFIlastConnectedToDeviceName=Filter Test AP");
            var apEvent = AddEvent("AP Offline", "UNIFIdeviceIp=198.18.6.3 UNIFIdeviceName=Filter Test AP");
            var apNameEvent = AddEvent("AP Online", "UNIFIdeviceName=Filter Test AP");
            var unidentifiedEvent = AddEvent("Other Event", "msg=No device identifier");
            var listedOnly = (CheckBox)window.FindName("NetworkListedDevicesOnly");
            listedOnly.IsChecked = true;
            if (((TextBlock)window.FindName("NetworkDeviceFilterStatus")).Visibility != Visibility.Visible ||
                ((TextBlock)window.FindName("NetworkDisconnectStatus")).Visibility != Visibility.Visible ||
                ((TextBlock)window.FindName("NetworkRoamingStatus")).Visibility != Visibility.Visible ||
                ((TextBlock)window.FindName("NetworkApHealthStatus")).Visibility != Visibility.Visible)
                throw new InvalidOperationException("Device filter and diagnostic insights must remain visible.");
            if (!timeline.Items.Contains(receivedEvent) || !timeline.Items.Contains(fallbackEvent) ||
                !timeline.Items.Contains(apEvent) || !timeline.Items.Contains(apNameEvent) ||
                timeline.Items.Contains(conflictingEvent) || timeline.Items.Contains(otherClientEvent) ||
                timeline.Items.Contains(unidentifiedEvent))
                throw new InvalidOperationException("Listed-device filtering did not correctly identify reader and AP events.");
            fallbackReader.UnifiMac = "02:00:00:00:00:99";
            typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            if (timeline.Items.Contains(fallbackEvent))
                throw new InvalidOperationException("A conflicting known reader MAC must prevent IP fallback.");
            var duplicateAp = new AccessPointRow("198.18.6.5", "Filter Test AP", "");
            window.AccessPointRows.Add(duplicateAp);
            typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            if (timeline.Items.Contains(apNameEvent) || !timeline.Items.Contains(apEvent))
                throw new InvalidOperationException("Ambiguous AP names must not match, but a matching AP IP should.");
            window.AccessPointRows.Remove(duplicateAp);
            listedOnly.IsChecked = false;
            if (!timeline.Items.Contains(otherClientEvent) || !timeline.Items.Contains(unidentifiedEvent))
                throw new InvalidOperationException("Turning off the device filter must restore retained events.");
            foreach (var item in new[] { fallbackEvent, conflictingEvent, otherClientEvent, apEvent, apNameEvent, unidentifiedEvent })
                events.Remove(item);
            fallbackReader.UnifiMac = "";
            var warningList = (ItemsControl)window.FindName("NetworkDisconnectWarnings");
            var disconnectStatus = (TextBlock)window.FindName("NetworkDisconnectStatus");
            var analysisEvents = new List<UnifiLogEvent>();
            UnifiLogEvent AddAnalysisEvent(DateTimeOffset time, string name, string mac, string ip, string ap = "", string reason = "")
            {
                var item = new UnifiLogEvent(time, name, mac, ap, "", reason, "", ClientIp: ip);
                analysisEvents.Add(item);
                events.Insert(0, item);
                return item;
            }
            void RefreshAnalysis() => typeof(MainWindow)
                .GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            var analysisNow = DateTimeOffset.Now;
            for (var index = 0; index < 2; index++)
                AddAnalysisEvent(analysisNow.AddSeconds(-10 - index), "WiFi Client Disconnected",
                    knownReader.UnifiMac, knownReader.Ip);
            AddAnalysisEvent(analysisNow.AddMinutes(-5).AddSeconds(-1), "WiFi Client Disconnected",
                knownReader.UnifiMac, knownReader.Ip);
            AddAnalysisEvent(analysisNow, "WiFi Client Disconnected", "02:00:00:00:00:03", knownReader.Ip);
            AddAnalysisEvent(analysisNow, "WiFi Client Connected", knownReader.UnifiMac, knownReader.Ip);
            RefreshAnalysis();
            if (warningList.Items.Count != 0 || !disconnectStatus.Text.Contains("no reader"))
                throw new InvalidOperationException("Three recent disconnects and unrelated events must not trigger a warning.");
            var newestKnown = AddAnalysisEvent(analysisNow, "WiFi Client Disconnected", knownReader.UnifiMac, knownReader.Ip,
                "Lobby AP", "Client left");
            for (var index = 0; index < 4; index++)
                AddAnalysisEvent(analysisNow.AddSeconds(-index), "WiFi Client Disconnected", "", fallbackReader.Ip);
            filter.Text = "not in event";
            RefreshAnalysis();
            var warnings = warningList.Items.Cast<string>().ToArray();
            if (warnings.Length != 2 ||
                !warnings.Any(value => value.Contains("Reader filter1") && value.Contains("4 disconnect") &&
                    value.Contains("Lobby AP") && value.Contains("Client left")) ||
                !warnings.Any(value => value.Contains("Reader filter2") && value.Contains("4 disconnect")))
                throw new InvalidOperationException("Repeated disconnect warnings must match readers independently of timeline filters.");
            filter.Clear();
            events.Remove(newestKnown);
            AddAnalysisEvent(analysisNow.AddMinutes(-5).AddSeconds(-1), "WiFi Client Disconnected",
                knownReader.UnifiMac, knownReader.Ip);
            RefreshAnalysis();
            if (warningList.Items.Cast<string>().Any(value => value.Contains("Reader filter1")) ||
                !warningList.Items.Cast<string>().Any(value => value.Contains("Reader filter2")))
                throw new InvalidOperationException("Warnings must expire when the fourth disconnect leaves the five-minute window.");
            var duplicateMac = new ReaderRow("STS", "Duplicate", "3", "filter3", "198.18.6.6", "No", "", false)
                { UnifiMac = knownReader.UnifiMac };
            events.Insert(0, newestKnown);
            window.ReaderRows.Add(duplicateMac);
            RefreshAnalysis();
            if (warningList.Items.Cast<string>().Any(value => value.Contains("Reader filter1")))
                throw new InvalidOperationException("Ambiguous reader MACs must not produce reader warnings.");
            window.ReaderRows.Remove(duplicateMac);
            foreach (var item in analysisEvents)
                events.Remove(item);
            RefreshAnalysis();
            if (warningList.Items.Count != 0)
                throw new InvalidOperationException("Warnings must clear when recent disconnects are no longer retained.");

            var roamingWarnings = (ItemsControl)window.FindName("NetworkRoamingWarnings");
            var roamingStatus = (TextBlock)window.FindName("NetworkRoamingStatus");
            var roamBytes = Encoding.UTF8.GetBytes(
                "CEF:0|Ubiquiti|UniFi Network|9.3|402|WiFi Client Roamed|2|UNIFIclientMac=0a:be:db:c8:0d:81 UNIFIconnectedToDeviceName=Lobby AP");
            for (var index = 0; index < 3; index++)
                client.Send(roamBytes, roamBytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(200));
            if (roamingWarnings.Items.Count != 0 || !roamingStatus.Text.Contains("no reader"))
                throw new InvalidOperationException("Three roaming events must not trigger a warning.");
            client.Send(roamBytes, roamBytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(200));
            if (roamingWarnings.Items.Count != 1 ||
                !roamingWarnings.Items.Cast<string>().Single().Contains("4 roaming-related events") ||
                !roamingWarnings.Items.Cast<string>().Single().Contains("Lobby AP"))
                throw new InvalidOperationException("Four received roaming events must identify the reader and reported AP.");
            window.ReaderRows.Add(duplicateMac);
            RefreshAnalysis();
            if (roamingWarnings.Items.Count != 0)
                throw new InvalidOperationException("Ambiguous reader MACs must not produce roaming warnings.");
            window.ReaderRows.Remove(duplicateMac);
            foreach (var item in events.Where(item => item.Name.Contains("Roamed", StringComparison.OrdinalIgnoreCase)).ToArray())
                events.Remove(item);
            AddAnalysisEvent(analysisNow.AddMinutes(-5).AddSeconds(-1), "WiFi Client Roamed",
                knownReader.UnifiMac, knownReader.Ip);
            for (var index = 0; index < 3; index++)
                AddAnalysisEvent(analysisNow.AddSeconds(-index), "WiFi Client Roamed",
                    knownReader.UnifiMac, knownReader.Ip);
            AddAnalysisEvent(analysisNow, "WiFi Client Roamed", "02:00:00:00:00:03", knownReader.Ip);
            RefreshAnalysis();
            if (roamingWarnings.Items.Count != 0)
                throw new InvalidOperationException("Expired or conflicting roaming events must not count toward the threshold.");
            for (var index = 0; index < 4; index++)
                AddAnalysisEvent(analysisNow.AddSeconds(-index), "WiFi Client Roamed", "", fallbackReader.Ip);
            filter.Text = "not in event";
            RefreshAnalysis();
            if (roamingWarnings.Items.Count != 1 ||
                !roamingWarnings.Items.Cast<string>().Single().Contains("Reader filter2"))
                throw new InvalidOperationException("Roaming must match a unique reader IP independently of timeline search.");
            filter.Clear();
            foreach (var item in analysisEvents)
                events.Remove(item);

            var apInsights = (ItemsControl)window.FindName("NetworkApHealthEvents");
            var apBytes = Encoding.UTF8.GetBytes(
                "CEF:0|Ubiquiti|UniFi Network|9.3|403|AP Offline|2|UNIFIdeviceIp=198.18.6.3 msg=Power lost");
            client.Send(apBytes, apBytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(200));
            if (apInsights.Items.Count != 1 || !apInsights.Items.Cast<string>().Single().Contains("AP Offline"))
                throw new InvalidOperationException("Received AP health events must immediately update the insights.");
            foreach (var item in events.Where(item => item.RawCef.Contains("|AP Offline|", StringComparison.Ordinal)).ToArray())
                events.Remove(item);
            var apOffline = AddEvent("AP Offline", "UNIFIdeviceIp=198.18.6.3 UNIFIdeviceName=Filter Test AP msg=Power lost");
            var apRecovery = AddEvent("AP Online", "UNIFIdeviceName=Filter Test AP");
            var apUplink = AddEvent("AP Uplink Changed", "UNIFIdeviceIp=198.18.6.3 reason=Link changed");
            var otherAp = AddEvent("AP Offline", "UNIFIdeviceIp=198.18.6.7 UNIFIdeviceName=Filter Test AP");
            var clientEvent = AddEvent("WiFi Client Disconnected", "UNIFIclientMac=02:00:00:00:00:04 UNIFIdeviceIp=198.18.6.3");
            var oldAp = new UnifiLogEvent(analysisNow.AddHours(-4), "AP Offline", "", "", "", "", "",
                DeviceIp: listedAp.Ip);
            events.Insert(0, oldAp);
            var windowFilter = (ComboBox)window.FindName("NetworkEventWindow");
            windowFilter.SelectedIndex = 0;
            filter.Text = "not in event";
            RefreshAnalysis();
            var apMessages = apInsights.Items.Cast<string>().ToArray();
            if (apMessages.Length != 3 || !apMessages.Any(value => value.Contains("AP Offline") && value.Contains("Power lost")) ||
                !apMessages.Any(value => value.Contains("AP Online")) ||
                !apMessages.Any(value => value.Contains("AP Uplink Changed") && value.Contains("Link changed")))
                throw new InvalidOperationException("AP insights must include only matching device events in the selected window.");
            window.ReaderRows.Add(duplicateMac);
            window.AccessPointRows.Add(duplicateAp);
            RefreshAnalysis();
            if (apInsights.Items.Count != 2 || apInsights.Items.Cast<string>().Any(value => value.Contains("AP Online")))
                throw new InvalidOperationException("Ambiguous AP names must not match without an IP.");
            window.ReaderRows.Remove(duplicateMac);
            window.AccessPointRows.Remove(duplicateAp);
            windowFilter.SelectedIndex = 1;
            RefreshAnalysis();
            if (apInsights.Items.Count != 4)
                throw new InvalidOperationException("AP insights must follow the selected time window.");
            var extraApEvents = Enumerable.Range(0, 10)
                .Select(_ => AddEvent("AP Uplink Changed", "UNIFIdeviceIp=198.18.6.3")).ToArray();
            RefreshAnalysis();
            if (apInsights.Items.Count != 10 ||
                !((TextBlock)window.FindName("NetworkApHealthStatus")).Text.Contains("showing 10 of 14"))
                throw new InvalidOperationException("AP insights must show at most the 10 latest matching events.");
            filter.Clear();
            foreach (var item in new[] { apOffline, apRecovery, apUplink, otherAp, clientEvent, oldAp }.Concat(extraApEvents))
                events.Remove(item);
            window.ReaderRows.Remove(knownReader);
            window.ReaderRows.Remove(fallbackReader);
            window.AccessPointRows.Remove(listedAp);
            typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            var now = DateTimeOffset.Now;
            foreach (var age in new[] { 2, 4, 8, 16, 25 })
                events.Add(new UnifiLogEvent(now.AddHours(-age), "WiFi Client Disconnected",
                    "0A:BE:DB:C8:0D:81", "", "", "", ""));
            var eventWindow = (ComboBox)window.FindName("NetworkEventWindow");
            for (var index = 0; index < 4; index++)
            {
                eventWindow.SelectedIndex = index;
                var expected = index + 2;
                if (timeline.Items.Count != expected)
                    throw new InvalidOperationException($"Window {index} did not filter the timeline: {timeline.Items.Count}.");
            }
            if (events.Count != 5)
                throw new InvalidOperationException("Events older than 24 hours were not removed from retention.");
            eventWindow.SelectedIndex = 0;
            filter.Text = "not in event";
            if (timeline.Items.Count != 0)
                throw new InvalidOperationException("Text search must filter events in the selected window.");
            filter.Clear();
            events.Insert(1, new UnifiLogEvent(DateTimeOffset.Now.AddHours(-3).AddMilliseconds(500),
                "WiFi Client Disconnected", "0A:BE:DB:C8:0D:81", "", "", "", ""));
            typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            if (timeline.Items.Count != 3)
                throw new InvalidOperationException("Event just inside the selected window was not shown.");
            PumpDispatcher(TimeSpan.FromMilliseconds(700));
            typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            if (timeline.Items.Count != 2 || events.Count != 6)
                throw new InvalidOperationException("Sliding window must hide expired events without removing retained history.");
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (!start.IsEnabled || !status.Text.Contains("Collection stopped"))
                throw new InvalidOperationException("Listener did not stop cleanly.");

            var autoStart = (CheckBox)window.FindName("NetworkAutoStart");
            var save = (Button)window.FindName("NetworkSaveSettingsButton");
            var settingsStatus = (TextBlock)window.FindName("NetworkSettingsStatus");
            autoStart.IsChecked = true;
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (settingsStore.Load() is not { AutoStart: true } saved ||
                saved.BindAddress != "127.0.0.1" || saved.SenderAddress != "127.0.0.1" || saved.Port != port)
                throw new InvalidOperationException("Automatic collection settings were not saved.");
            sender.Text = "invalid";
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!settingsStatus.Text.Contains("valid") || settingsStore.Load()?.SenderAddress != "127.0.0.1")
                throw new InvalidOperationException("Invalid settings must be rejected without overwriting saved settings.");

            var restarted = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                restarted.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                if (!((Button)restarted.FindName("NetworkStopButton")).IsEnabled ||
                    ((TextBox)restarted.FindName("NetworkPortInput")).Text != port.ToString())
                    throw new InvalidOperationException("Saved automatic collection did not start.");
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
                PumpDispatcher(TimeSpan.FromMilliseconds(250));
                if (((DataGrid)restarted.FindName("NetworkTimelineGrid")).Items.Count != 1)
                    throw new InvalidOperationException("Automatically started listener did not receive an event.");
                ((Button)restarted.FindName("NetworkStopButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                restarted.Hide();
                restarted.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                if (!((Button)restarted.FindName("NetworkStartButton")).IsEnabled)
                    throw new InvalidOperationException("Showing the window again must not restart stopped collection.");
                ((CheckBox)restarted.FindName("NetworkAutoStart")).IsChecked = false;
                ((Button)restarted.FindName("NetworkSaveSettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { restarted.Close(); }

            var disabled = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                disabled.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                if (!((Button)disabled.FindName("NetworkStartButton")).IsEnabled ||
                    ((Button)disabled.FindName("NetworkStopButton")).IsEnabled)
                    throw new InvalidOperationException("Disabled automatic collection must not start.");
                ((CheckBox)disabled.FindName("NetworkAutoStart")).IsChecked = true;
                ((Button)disabled.FindName("NetworkSaveSettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { disabled.Close(); }

            var closing = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            closing.Show();
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (!((Button)closing.FindName("NetworkStopButton")).IsEnabled)
                throw new InvalidOperationException("Automatic listener did not start before shutdown test.");
            closing.Close();
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            using (var occupied = new UdpClient(new IPEndPoint(IPAddress.Loopback, port)))
            {
                var failed = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
                try
                {
                    failed.Show();
                    PumpDispatcher(TimeSpan.FromMilliseconds(150));
                    typeof(MainWindow).GetMethod("UpdateNetworkDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .Invoke(failed, null);
                    if (!((TextBlock)failed.FindName("NetworkCollectionStatus")).Text.Contains("Could not start UDP listener") ||
                        ((TextBlock)failed.FindName("NetworkCollectionStatus")).Visibility != Visibility.Visible ||
                        ((TextBlock)failed.FindName("NetworkCollectionState")).Text != "Stopped" ||
                        !((Button)failed.FindName("NetworkStartButton")).IsEnabled)
                        throw new InvalidOperationException("Automatic listener bind failures must be reported.");
                }
                finally { failed.Close(); }
            }

            File.WriteAllText(settingsPath, "{\"BindAddress\":\"invalid\",\"SenderAddress\":\"127.0.0.1\",\"Port\":5514,\"AutoStart\":true}");
            var invalid = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                invalid.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                if (!((TextBlock)invalid.FindName("NetworkSettingsStatus")).Text.Contains("invalid") ||
                    !((Button)invalid.FindName("NetworkStartButton")).IsEnabled)
                    throw new InvalidOperationException("Invalid saved settings must be reported without starting collection.");
            }
            finally { invalid.Close(); }

            File.WriteAllText(settingsPath, "{ malformed");
            var malformed = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                if (!((TextBlock)malformed.FindName("NetworkSettingsStatus")).Text.Contains("Could not load") ||
                    File.ReadAllText(settingsPath) != "{ malformed")
                    throw new InvalidOperationException("Malformed saved settings must be reported and preserved.");
            }
            finally { malformed.Close(); }

            var unwritable = new MainWindow(new ServiceMonitoringSettingsStore(),
                new NetworkCollectionSettingsStore(Path.GetTempPath()), historyStore);
            try
            {
                ((TextBox)unwritable.FindName("NetworkBindInput")).Text = "127.0.0.1";
                ((TextBox)unwritable.FindName("NetworkSenderInput")).Text = "127.0.0.1";
                ((TextBox)unwritable.FindName("NetworkPortInput")).Text = port.ToString();
                ((Button)unwritable.FindName("NetworkSaveSettingsButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!((TextBlock)unwritable.FindName("NetworkSettingsStatus")).Text.Contains("Could not save"))
                    throw new InvalidOperationException("Settings save failures must be reported.");
            }
            finally { unwritable.Close(); }

            var clearHistory = typeof(MainWindow).GetMethod("ClearNetworkHistory", BindingFlags.NonPublic | BindingFlags.Instance)!;
            clearHistory.Invoke(window, null);
            var saveHistory = (CheckBox)window.FindName("NetworkSaveHistory");
            if (saveHistory.IsChecked == true || events.Count != 0 || historyStore.Load().Events.Count != 0)
                throw new InvalidOperationException("History saving must default off and clearing must remove retained events.");
            var sessionEvent = new UnifiLogEvent(DateTimeOffset.Now.AddSeconds(-1), "WiFi Client Disconnected",
                "0A:BE:DB:C8:0D:81", "", "", "", "", "CEF:0|session-only");
            events.Add(sessionEvent);
            var sessionResult = ((bool Success, string Message))typeof(MainWindow)
                .GetMethod("RecordManualSwipe", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, [sessionEvent])!;
            if (!sessionResult.Success || !sessionResult.Message.Contains("session only") ||
                historyStore.Load().ManualSwipeResults.Count != 0)
                throw new InvalidOperationException("Manual tests must remain session-only while history saving is disabled.");
            clearHistory.Invoke(window, null);
            saveHistory.IsChecked = true;
            if (historyStore.Load().SaveHistory != true)
                throw new InvalidOperationException("Enabling history saving must persist the preference.");
            sender.Text = "127.0.0.1";
            autoStart.IsChecked = false;
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            PumpDispatcher(TimeSpan.FromMilliseconds(200));
            if (events.Count != 1)
                throw new InvalidOperationException("Could not receive an event for history persistence.");
            window.ReaderRows.Add(knownReader);
            var recoveryPanel = (Expander)window.FindName("NetworkRecoveryPanel");
            recoveryPanel.IsExpanded = true;
            var recoveryGrid = (DataGrid)window.FindName("NetworkRecoveryGrid");
            if (recoveryGrid.Items.OfType<MainWindow.ReaderRecoveryRow>().Single(row => row.Mac == knownReader.UnifiMac)
                    .Recovery != "Recovery unverified")
                throw new InvalidOperationException("A missing reconnect must remain unverified in the reader list.");
            var recordSwipe = typeof(MainWindow).GetMethod("RecordManualSwipe", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var recordResult = ((bool Success, string Message))recordSwipe.Invoke(window, [events.Single()])!;
            if (!recordResult.Success || !recoveryGrid.Items.OfType<MainWindow.ReaderRecoveryRow>()
                    .Single(row => row.Mac == knownReader.UnifiMac).Recovery.StartsWith("Operational"))
                throw new InvalidOperationException("A manual swipe should update the selected reader's recovery status.");
            window.ReaderRows.Remove(knownReader);
            recoveryPanel.IsExpanded = false;
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (events.Count != 1)
                throw new InvalidOperationException("Restarting collection must retain events.");
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            var apLogs = (List<UnifiApLogEvent>)typeof(MainWindow)
                .GetField("_networkApEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            var apLogTime = DateTimeOffset.Now;
            apLogs.Add(new UnifiApLogEvent(apLogTime, apLogTime, "10.0.0.2", "Test AP",
                "0A:BE:DB:C8:0D:81", "hostapd", "test AP log"));
            typeof(MainWindow).GetMethod("MarkNetworkHistoryDirty", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            typeof(MainWindow).GetMethod("SaveNetworkHistoryInBackground", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, null);
            PumpDispatcher(TimeSpan.FromMilliseconds(500));
            var savedHistory = historyStore.Load();
            if (savedHistory.Events is not [var persisted] || persisted.RawCef != message ||
                savedHistory.ApEvents is not [var persistedAp] || persistedAp.RawLine != "test AP log" ||
                savedHistory.ManualSwipeResults.Count != 1 || savedHistory.ManualSwipeResults[0].EventRawCef != message)
                throw new InvalidOperationException("CEF and AP events and manual swipe results must be saved.");

            var csvPath = Path.Combine(Path.GetTempPath(), $"EmbedDashboard-export-{Guid.NewGuid():N}.csv");
            try
            {
                var csvEvent = new UnifiLogEvent(DateTimeOffset.Now, "CSV test", "", "", "", "=1+2",
                    "comma, \"quotes\"\nnext line", "CEF:0|test");
                var hiddenEvent = new UnifiLogEvent(DateTimeOffset.Now, "hidden", "", "", "", "", "", "");
                events.Insert(0, csvEvent);
                events.Insert(0, hiddenEvent);
                filter.Text = "CSV test";
                NetworkEventHistoryStore.Export(csvPath, timeline.Items.OfType<UnifiLogEvent>());
                using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(csvPath)
                {
                    TextFieldType = Microsoft.VisualBasic.FileIO.FieldType.Delimited,
                    HasFieldsEnclosedInQuotes = true
                };
                parser.SetDelimiters(",");
                var header = parser.ReadFields();
                var row = parser.ReadFields();
                if (header?.Length != 10 || row?.Length != 10 || row[1] != "CSV test" ||
                    row[5] != "'=1+2" || row[6] != "comma, \"quotes\"\nnext line" ||
                    row[7] != "CEF:0|test" || !parser.EndOfData)
                    throw new InvalidOperationException("CSV export must include only visible events and safely escape fields.");
                filter.Clear();
                events.Remove(csvEvent);
                events.Remove(hiddenEvent);
            }
            finally { File.Delete(csvPath); }

            saveHistory.IsChecked = false;
            if (historyStore.Load() is not { SaveHistory: false, Events.Count: 1 })
                throw new InvalidOperationException("Disabling saving must keep previously saved events.");
            var restored = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                restored.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                if (((CheckBox)restored.FindName("NetworkSaveHistory")).IsChecked == true ||
                    ((DataGrid)restored.FindName("NetworkTimelineGrid")).Items.Count != 1 ||
                    ((List<UnifiManualSwipeResult>)typeof(MainWindow)
                        .GetField("_networkManualSwipeResults", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(restored)!).Count != 1)
                    throw new InvalidOperationException("Previously saved events must load even when saving is off.");
                ((CheckBox)restored.FindName("NetworkSaveHistory")).IsChecked = true;
                var concurrent = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
                try
                {
                    if (((CheckBox)concurrent.FindName("NetworkSaveHistory")).IsEnabled ||
                        ((Button)concurrent.FindName("NetworkClearHistoryButton")).IsEnabled ||
                        !((TextBlock)concurrent.FindName("NetworkHistoryStatus")).Text.Contains("Could not access"))
                        throw new InvalidOperationException("Another dashboard must not overwrite an active history writer.");
                }
                finally { concurrent.Close(); }
                ((Button)restored.FindName("NetworkStartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
                PumpDispatcher(TimeSpan.FromMilliseconds(200));
            }
            finally { restored.Close(); }
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (historyStore.Load() is not { SaveHistory: true, Events.Count: 2 })
                throw new InvalidOperationException("Normal shutdown must flush newly received events.");
            saveHistory.IsChecked = true;
            if (saveHistory.IsChecked == true ||
                !((TextBlock)window.FindName("NetworkHistoryStatus")).Text.Contains("changed in another dashboard") ||
                historyStore.Load().Events.Count != 2)
                throw new InvalidOperationException("A stale dashboard must not overwrite newer saved history.");

            var savingOff = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                savingOff.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                ((CheckBox)savingOff.FindName("NetworkSaveHistory")).IsChecked = false;
                ((Button)savingOff.FindName("NetworkStartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
                PumpDispatcher(TimeSpan.FromMilliseconds(200));
                if (((DataGrid)savingOff.FindName("NetworkTimelineGrid")).Items.Count != 3)
                    throw new InvalidOperationException("Collection must continue after saving is disabled.");
            }
            finally { savingOff.Close(); }
            PumpDispatcher(TimeSpan.FromMilliseconds(150));
            if (historyStore.Load() is not { SaveHistory: false, Events.Count: 2 })
                throw new InvalidOperationException("Events received after disabling saving must not be written to disk.");

            var cleared = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                cleared.Show();
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                ((Button)cleared.FindName("NetworkStartButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((TextBox)cleared.FindName("NetworkEventFilter")).Text = "hidden by filter";
                clearHistory.Invoke(cleared, null);
                var clearedEvents = (System.Collections.ObjectModel.ObservableCollection<UnifiLogEvent>)typeof(MainWindow)
                    .GetField("_networkEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(cleared)!;
                if (clearedEvents.Count != 0 || historyStore.Load().Events.Count != 0 ||
                    historyStore.Load().ManualSwipeResults.Count != 0 ||
                    historyStore.Load().ApEvents.Count != 0 ||
                    !((Button)cleared.FindName("NetworkStopButton")).IsEnabled)
                    throw new InvalidOperationException("Clear must remove all saved and retained events even when filtered.");
                client.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
                PumpDispatcher(TimeSpan.FromMilliseconds(200));
                if (clearedEvents.Count != 1)
                    throw new InvalidOperationException("Collection must continue after clearing history.");
                clearHistory.Invoke(cleared, null);
                ((Button)cleared.FindName("NetworkStopButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpDispatcher(TimeSpan.FromMilliseconds(150));
                ((CheckBox)cleared.FindName("NetworkSaveHistory")).IsChecked = true;
                clearedEvents.Add(new UnifiLogEvent(DateTimeOffset.Now, "pending", "", "", "", "", "", ""));
                typeof(MainWindow).GetMethod("MarkNetworkHistoryDirty", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(cleared, null);
                typeof(MainWindow).GetMethod("SaveNetworkHistoryInBackground", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(cleared, null);
                clearHistory.Invoke(cleared, null);
                PumpDispatcher(TimeSpan.FromMilliseconds(200));
                if (clearedEvents.Count != 0 || historyStore.Load().Events.Count != 0)
                    throw new InvalidOperationException("A pending history save must not restore cleared events.");
            }
            finally { cleared.Close(); }

            var retentionEvents = Enumerable.Range(0, 10002)
                .Select(index => new UnifiLogEvent(DateTimeOffset.Now.AddMilliseconds(-index),
                    $"event {index}", "", "", "", "", "", "CEF:0|test")).ToList();
            retentionEvents.Add(new UnifiLogEvent(DateTimeOffset.Now.AddHours(-25), "expired", "", "", "", "", "", ""));
            historyStore.Save(false, retentionEvents);
            var retention = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                var loaded = (System.Collections.ObjectModel.ObservableCollection<UnifiLogEvent>)typeof(MainWindow)
                    .GetField("_networkEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(retention)!;
                if (loaded.Count != 10000 || historyStore.Load().Events.Count != 10000 ||
                    loaded.Any(item => item.Name == "expired"))
                    throw new InvalidOperationException("Saved history must enforce both the 24-hour and 10,000-event limits.");
            }
            finally { retention.Close(); }

            File.WriteAllText(historyPath, "{ malformed");
            var damagedHistory = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore, historyStore);
            try
            {
                if (!((TextBlock)damagedHistory.FindName("NetworkHistoryStatus")).Text.Contains("Could not load") ||
                    ((CheckBox)damagedHistory.FindName("NetworkSaveHistory")).IsEnabled ||
                    File.ReadAllText(historyPath) != "{ malformed")
                    throw new InvalidOperationException("Malformed history must be reported and preserved until explicitly cleared.");
                clearHistory.Invoke(damagedHistory, null);
                if (!((CheckBox)damagedHistory.FindName("NetworkSaveHistory")).IsEnabled ||
                    historyStore.Load().Events.Count != 0)
                    throw new InvalidOperationException("Clearing damaged history must reset the history store.");
            }
            finally { damagedHistory.Close(); }

            var badHistoryPath = Path.Combine(Path.GetTempPath(), $"EmbedDashboard-bad-events-{Guid.NewGuid():N}");
            var badHistory = new MainWindow(new ServiceMonitoringSettingsStore(), settingsStore,
                new NetworkEventHistoryStore(badHistoryPath));
            try
            {
                Directory.CreateDirectory(badHistoryPath);
                var toggle = (CheckBox)badHistory.FindName("NetworkSaveHistory");
                toggle.IsChecked = true;
                if (toggle.IsChecked == true ||
                    !((TextBlock)badHistory.FindName("NetworkHistoryStatus")).Text.Contains("Could not change"))
                    throw new InvalidOperationException("A failed history write must be reported and leave saving disabled.");
                Directory.Delete(badHistoryPath);
                toggle.IsChecked = true;
                if (toggle.IsChecked != true)
                    throw new InvalidOperationException("History saving must be retryable after a write failure.");
                File.Delete(badHistoryPath);
                Directory.CreateDirectory(badHistoryPath);
                var badEvents = (System.Collections.ObjectModel.ObservableCollection<UnifiLogEvent>)typeof(MainWindow)
                    .GetField("_networkEvents", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(badHistory)!;
                badEvents.Add(new UnifiLogEvent(DateTimeOffset.Now, "test", "", "", "", "", "", ""));
                typeof(MainWindow).GetMethod("MarkNetworkHistoryDirty", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(badHistory, null);
                typeof(MainWindow).GetMethod("SaveNetworkHistoryInBackground", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(badHistory, null);
                PumpDispatcher(TimeSpan.FromMilliseconds(500));
                if (!((TextBlock)badHistory.FindName("NetworkHistoryStatus")).Text.Contains("Could not save"))
                    throw new InvalidOperationException("Background history save failures must be reported.");
                Directory.Delete(badHistoryPath);
                toggle.IsChecked = false;
            }
            finally
            {
                badHistory.Close();
                if (Directory.Exists(badHistoryPath))
                    Directory.Delete(badHistoryPath);
                File.Delete(badHistoryPath);
                File.Delete(badHistoryPath + ".lock");
            }
        }

        static void PumpDispatcher(TimeSpan duration)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = duration };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        CheckReaderPingSummary(window);
        var count = (TextBlock)window.FindName("ReaderVisibleCount");
        var typeFilter = (ComboBox)window.FindName("ReaderTypeFilter");
        var search = (TextBox)window.FindName("ReaderSearchInput");
        var showRetired = (CheckBox)window.FindName("ShowRetiredReaders");
        AssertCount(count, "0 shown of 0");

        window.ReaderRows.Add(new ReaderRow("STS", "Active", "1", "1", "", "No", "", false));
        window.ReaderRows.Add(new ReaderRow("STP", "Retired", "2", "2", "", "No", "", true));
        typeFilter.SelectedIndex = 2;
        AssertCount(count, "0 shown of 2");
        showRetired.IsChecked = true;
        AssertCount(count, "1 shown of 2");
        search.Text = "missing";
        AssertCount(count, "0 shown of 2");

        CheckDeviceRowDetails(window);
        CheckAccessPointDetailsColors(window);
        CheckAccessPointUnifiRange(window);
        CheckServerLogs(window);
        CheckServiceMonitoring();
        CheckSupportSnapshot(window);

        var remoteServices = new RemoteServicesWindow("Test", "127.0.0.1");
        remoteServices.Close();
        var credentials = new DeviceCredentialWindow("127.0.0.1", "Test");
        credentials.Close();
        var admin = new RemoteAdminWindow("Test", "127.0.0.1");
        admin.Close();
        var settings = new DeviceSettings();
        var discovery = new DeviceDiscoveryWindow("localhost", false, _ => false, _ => { }, _ => { }, _ => { });
        discovery.Close();
        var snapshot = new StationSnapshotWindow("Test", "127.0.0.1", settings, () => { }, _ => { });
        snapshot.Close();
        var software = new StationSoftwareWindow("127.0.0.1", settings.Software, () => { });
        software.Close();
        window.Close();
        Console.WriteLine("Startup, reader filter, device selection, theme and device window smoke test passed.");
    }

    private static void CheckWindowIcon(MainWindow window)
    {
        var resource = Application.GetResourceStream(
            new Uri("pack://application:,,,/EmbedDashboard;component/dashboard.ico"));
        if (resource is null)
            throw new InvalidOperationException("Dashboard icon resource is missing.");

        using (resource.Stream)
        {
            var decoder = BitmapDecoder.Create(resource.Stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var handle = new WindowInteropHelper(window).EnsureHandle();
            var icon = SendMessage(handle, 0x007F, new IntPtr(1), IntPtr.Zero);
            if (icon == IntPtr.Zero)
                throw new InvalidOperationException("Dashboard window did not set its native large icon.");

            var actual = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var expected = decoder.Frames.FirstOrDefault(frame => frame.PixelWidth == actual.PixelWidth && frame.PixelHeight == actual.PixelHeight)
                ?? throw new InvalidOperationException("Dashboard icon has no matching frame for the native window icon.");
            if (!GetPixels(actual).SequenceEqual(GetPixels(expected)))
                throw new InvalidOperationException("Native window icon does not match the dashboard icon.");
        }
    }

    private static byte[] GetPixels(BitmapSource source)
    {
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);

    private static void CheckSqlMaintenanceSettings(MainWindow window)
    {
        const string previousSettings = """
            {"Server":"localhost","Maintenance":{"LogicalLogName":"ECS7_log","ShrinkTargetMb":150,
            "GrowthMb":64,"BackupDirectory":"E:\\SQL\\BACKUP","FullBackupMaxAgeMinutes":0}}
            """;
        var settings = JsonSerializer.Deserialize<SqlTabSettings>(previousSettings)
            ?? throw new InvalidOperationException("Previous SQL settings could not be read.");
        SqlDashboardService.ValidateMaintenanceSettings(settings.Maintenance);
        if (settings.Maintenance.BackupDirectory != @"E:\SQL\BACKUP" ||
            settings.Maintenance.LogicalLogName != "ECS7_log" ||
            settings.Maintenance.MaxSizeMb != 10240)
            throw new InvalidOperationException("Existing SQL maintenance settings were not retained.");
        if (window.FindName("SqlFullBackupAgeInput") is not null)
            throw new InvalidOperationException("The obsolete full-backup age setting is still displayed.");

        settings.Maintenance.ShrinkTargetMb = 0;
        try
        {
            SqlDashboardService.ValidateMaintenanceSettings(settings.Maintenance);
            throw new InvalidOperationException("Invalid shrink target was accepted.");
        }
        catch (ArgumentOutOfRangeException) { }

        settings.Maintenance.ShrinkTargetMb = 150;
        foreach (var invalidMax in new[] { 0, 149, 2097153 })
        {
            settings.Maintenance.MaxSizeMb = invalidMax;
            try
            {
                SqlDashboardService.ValidateMaintenanceSettings(settings.Maintenance);
                throw new InvalidOperationException($"Invalid maximum size {invalidMax} was accepted.");
            }
            catch (ArgumentException) { }
        }

        foreach (var validMax in new[] { 150, 2097152 })
        {
            settings.Maintenance.MaxSizeMb = validMax;
            SqlDashboardService.ValidateMaintenanceSettings(settings.Maintenance);
        }

        settings.Maintenance.MaxSizeMb = 25000;
        SqlDashboardService.ValidateMaintenanceSettings(settings.Maintenance);
        var saved = JsonSerializer.Serialize(settings);
        var reloaded = JsonSerializer.Deserialize<SqlTabSettings>(saved)
            ?? throw new InvalidOperationException("SQL settings could not be reloaded.");
        if (reloaded.Maintenance.MaxSizeMb != 25000)
            throw new InvalidOperationException("Maximum log size was not retained.");

        ((TextBox)window.FindName("SqlLogicalLogNameInput")).Text = "ECS7_log";
        ((TextBox)window.FindName("SqlShrinkTargetInput")).Text = "150";
        ((TextBox)window.FindName("SqlGrowthInput")).Text = "64";
        ((TextBox)window.FindName("SqlMaxSizeInput")).Text = "25000";
        ((TextBox)window.FindName("SqlBackupDirectoryInput")).Text = @"E:\SQL\BACKUP";
        var readSettings = typeof(MainWindow).GetMethod("TryReadSqlMaintenanceSettings", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("SQL maintenance settings reader was not found.");
        object?[] parameters = { null, null };
        if (readSettings.Invoke(window, parameters) is not true ||
            parameters[0] is not SqlMaintenanceSettings input || input.MaxSizeMb != 25000)
            throw new InvalidOperationException($"Maximum log size was not read from the UI: {parameters[1]}");

        var attempts = 0;
        var retries = 0;
        SqlDashboardService.ShrinkLog(() => { attempts++; return 200; }, () => retries++, 150);
        if (attempts != 3 || retries != 2)
            throw new InvalidOperationException("Unsuccessful shrinking did not stop after three attempts.");

        attempts = 0;
        retries = 0;
        SqlDashboardService.ShrinkLog(() => ++attempts == 2 ? 150 : 200, () => retries++, 150);
        if (attempts != 2 || retries != 1)
            throw new InvalidOperationException("Shrinking did not stop when the target was reached.");
    }

    private static void CheckAccessPointUnifiRange(MainWindow main)
    {
        var start = (TextBox)main.FindName("AccessPointRangeStart");
        var originalStart = start.Text;
        try
        {
            start.Text = originalStart == "192.168.10.1" ? "192.168.10.2" : "192.168.10.1";
            var before = main.AccessPointRows.ToArray();
            ((Button)main.FindName("AccessPointsUnifiButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var status = (TextBlock)main.FindName("AccessPointsUnifiStatusText");
            if (status.Text != "Save the access point range before checking UniFi." ||
                !before.SequenceEqual(main.AccessPointRows))
                throw new InvalidOperationException("UniFi check did not reject an unsaved range change.");
        }
        finally { start.Text = originalStart; }
    }

    private static void CheckAccessPointHostnameFilter(MainWindow main)
    {
        if (!MainWindow.IsExcludedAccessPointHostname("AP-STS-01") ||
            !MainWindow.IsExcludedAccessPointHostname("unit-stp-02") ||
            MainWindow.IsExcludedAccessPointHostname("Lobby-AP"))
        {
            throw new InvalidOperationException("The access point scan hostname filter is incorrect.");
        }

        if (main.FindName("AccessPointIpInput") is not TextBox ||
            main.FindName("AddAccessPointButton") is not Button)
        {
            throw new InvalidOperationException("Manual access point IP controls are missing.");
        }
    }

    private static void CheckAccessPointDetails(MainWindow main)
    {
        var grid = (DataGrid)main.FindName("AccessPointsGrid");
        if (!grid.RowStyle.Setters.OfType<EventSetter>().Any(setter =>
                setter.Handler?.Method.Name == "AccessPointRow_DoubleClick"))
        {
            throw new InvalidOperationException("Access point rows must open details on double-click.");
        }

        const string rawApiJson = """{"siteId":"site-1","device":{"futureField":"preserved"}}""";
        var accessPoint = new AccessPointRow("192.0.2.10", "Lobby AP", "2026-12-07 14:00", "Online")
        {
            Ping = "12 ms",
            Since = "2026-12-07 13:00",
            UnifiMatch = "IP match",
            Unifi = new UnifiAccessPointInfo(
                "192.0.2.10", "Lobby AP", "U6", "6.6.77", "ONLINE",
                "1d 2h 3m", "15%", "30%", "RX 2 Mbps / TX 3 Mbps",
                "Ch 6", "Ch 36", "5 GHz: 1%", "Visitors (2.4/5 GHz; VLAN 20)", rawApiJson)
        };
        var tabs = (TabControl)main.FindName("DashboardTabs");
        tabs.SelectedItem = tabs.Items.OfType<TabItem>()
            .Single(tab => tab.Header?.ToString() == "Readers");
        ((TabControl)main.FindName("ReaderSections")).SelectedIndex = 1;
        main.AccessPointRows.Add(accessPoint);
        try
        {
            main.Show();
            PumpLayout(main);
            grid.UpdateLayout();
            var row = grid.ItemContainerGenerator.ContainerFromItem(accessPoint) as DataGridRow
                ?? throw new InvalidOperationException("Access point row was not rendered.");
            row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent
            });
            var detailsWindow = Application.Current.Windows.OfType<AccessPointDetailsWindow>().Single();
            var summary = (TextBlock)detailsWindow.FindName("AccessPointSummaryText");
            var rawData = (TextBox)detailsWindow.FindName("UniFiRawDataText");
            if (!rawData.IsReadOnly || !summary.Text.Contains("Lobby AP") ||
                !summary.Text.Contains("Visitors") || !rawData.Text.Contains("futureField") ||
                !rawData.Text.Contains("preserved"))
            {
                throw new InvalidOperationException("Access point details must show the selected AP and full UniFi JSON.");
            }

            ((Button)detailsWindow.FindName("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Application.Current.Windows.OfType<AccessPointDetailsWindow>().Any())
            {
                throw new InvalidOperationException("Access point details window did not close.");
            }
        }
        finally
        {
            foreach (var detailsWindow in Application.Current.Windows.OfType<AccessPointDetailsWindow>().ToArray())
            {
                detailsWindow.Close();
            }
            main.AccessPointRows.Remove(accessPoint);
        }
    }

    private static void CheckReaderPingSummary(MainWindow main)
    {
        var offlineCount = (TextBlock)main.FindName("ReadersOfflineCount");
        var onlineNote = (TextBlock)main.FindName("ReadersOnlineNote");
        var update = typeof(MainWindow).GetMethod("UpdateReaderOnlineNote", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var online = new ReaderRow("STS", "Online", "", "1", "192.0.2.1", "", "", false) { Online = "Online" };
        var offline = new ReaderRow("STS", "Offline", "", "2", "192.0.2.2", "", "", false) { Online = "No reply" };
        var retired = new ReaderRow("STS", "Retired", "", "3", "192.0.2.3", "", "", true) { Online = "No reply" };
        var invalid = new ReaderRow("STS", "Invalid", "", "4", "bad-ip", "", "", false) { Online = "Bad IP" };
        var pending = new ReaderRow("STS", "Pending", "", "5", "192.0.2.5", "", "", false);
        var missingId = new ReaderRow("STS", "No reader", "", "", "192.0.2.6", "", "", false) { Online = "No reply" };
        var missingIp = new ReaderRow("STS", "No IP", "", "7", "", "", "", false) { Online = "No reply" };
        var paused = new ReaderRow("STS", "Paused", "", "8", "192.0.2.8", "Yes", "", false) { Online = "No reply" };
        var rows = new[] { online, offline, retired, invalid, pending, missingId, missingIp, paused };
        foreach (var row in rows) main.ReaderRows.Add(row);

        try
        {
            update.Invoke(main, null);
            if (offlineCount.Text != "1" || onlineNote.Text != "1 online")
                throw new InvalidOperationException("Reader ping counts must exclude paused readers from offline and include only active readers with actual ping results.");

            paused.Online = "Online";
            update.Invoke(main, null);
            if (offlineCount.Text != "1" || onlineNote.Text != "2 online")
                throw new InvalidOperationException("A paused reader that responds to ping must still count as online.");

            paused.Online = "No reply";
            offline.Online = "Online";
            online.Online = "Checking...";
            update.Invoke(main, null);
            if (offlineCount.Text != "0" || onlineNote.Text != "1 online")
                throw new InvalidOperationException("Reader ping counts must reflect changed and pending statuses.");
        }
        finally
        {
            foreach (var row in rows) main.ReaderRows.Remove(row);
        }
    }

    private static void CheckReaderDetails(MainWindow main)
    {
        var dashboard = ReaderDashboardService.BuildDashboard(new ReaderDatabaseSnapshot(
            "test-database",
            [new ReaderSwiper("swiper-1", "location-1", "game-1", 0, null, "Test reader", false)],
            [new ReaderUnit("reader-1", "swiper-1", "location-1", "192.0.2.1", "STS")]));
        if (dashboard.Rows.Single().SwiperId != "swiper-1")
        {
            throw new InvalidOperationException("Reader rows must retain their SQL swiper identity for row refresh.");
        }

        main.Show();
        var grid = (DataGrid)main.FindName("ReadersGrid");
        var parent = (Grid)grid.Parent;
        var index = parent.Children.IndexOf(grid);
        var originalItemsSource = grid.ItemsSource;
        var reader = new ReaderRow(
            "STS", "Reader detail test", "game-42", "reader-24", "192.0.2.24",
            "No", "2026-12-07 14:00", retired: false, locationId: "location-7")
        {
            Online = "Online",
            UnifiStatus = "Matched",
            UnifiAp = "Lobby AP",
            UnifiMac = "02:00:00:00:00:24",
            UnifiApUptime = "2d 3h",
            UnifiApRetries = "5 GHz: 1%"
        };
        var invalidIpReader = new ReaderRow(
            "STS", "Reader with invalid IP", "game-43", "reader-25", "not-an-ip",
            "No", "", retired: false)
        {
            Online = "Online",
            UnifiStatus = "UniFi unchanged"
        };
        main.ReaderRows.Add(reader);
        main.ReaderRows.Add(invalidIpReader);
        grid.ItemsSource = new[] { reader, invalidIpReader };
        parent.Children.Remove(grid);
        var host = new Window { Content = grid, Width = 1000, Height = 400, ShowInTaskbar = false };
        try
        {
            host.Show();
            PumpLayout(host);
            grid.ScrollIntoView(reader);
            PumpLayout(host);
            var row = grid.ItemContainerGenerator.ContainerFromItem(reader) as DataGridRow
                ?? throw new InvalidOperationException("Reader row was not rendered.");
            row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Control.MouseDoubleClickEvent
            });

            var detailsWindow = Application.Current.Windows.OfType<ReaderDetailsWindow>().Single();
            var details = (TextBox)detailsWindow.FindName("ReaderDetailsText");
            if (!details.IsReadOnly ||
                !details.Text.Contains(reader.Description) ||
                !details.Text.Contains(reader.LocationId) ||
                !details.Text.Contains(reader.ReaderId) ||
                !details.Text.Contains(reader.UnifiMac) ||
                !details.Text.Contains("Database: N/A"))
            {
                throw new InvalidOperationException("Reader details must display the selected reader's full details.");
            }

            ((Button)detailsWindow.FindName("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (Application.Current.Windows.OfType<ReaderDetailsWindow>().Any())
            {
                throw new InvalidOperationException("Reader details window did not close.");
            }

            grid.ScrollIntoView(invalidIpReader);
            PumpLayout(host);
            var invalidRow = grid.ItemContainerGenerator.ContainerFromItem(invalidIpReader) as DataGridRow
                ?? throw new InvalidOperationException("Invalid-IP reader row was not rendered.");
            var contextMenu = invalidRow.ContextMenu
                ?? throw new InvalidOperationException("Reader rows must have a refresh context menu.");
            contextMenu.PlacementTarget = invalidRow;
            contextMenu.IsOpen = true;
            PumpLayout(host);
            var menuItems = contextMenu.Items.OfType<MenuItem>().ToArray();
            if (!menuItems.Select(item => item.Header?.ToString()).SequenceEqual(
                    new[] { "Ping", "Ping and SQL Check", "Ping and UniFi Check", "Full Refresh", "Details" }))
            {
                throw new InvalidOperationException("The reader menu must provide the five refresh and details actions.");
            }

            var pingItem = menuItems.Single(item => item.Header?.ToString() == "Ping");
            if (pingItem.Tag is not DataGridRow { Item: ReaderRow contextReader } ||
                !ReferenceEquals(contextReader, invalidIpReader))
            {
                throw new InvalidOperationException("The reader menu must target its own row.");
            }

            pingItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            contextMenu.IsOpen = false;
            if (invalidIpReader.Online != "Bad IP" || reader.Online != "Online" ||
                invalidIpReader.UnifiStatus != "UniFi unchanged")
            {
                throw new InvalidOperationException("Per-reader refresh must update only the selected reader's ping status.");
            }
            if (((TextBlock)main.FindName("ReadersOfflineCount")).Text != "0" ||
                ((TextBlock)main.FindName("ReadersOnlineNote")).Text != "1 online")
            {
                throw new InvalidOperationException("A per-reader ping must update the summary without counting an invalid IP as offline.");
            }

            contextMenu.IsOpen = true;
            PumpLayout(host);
            menuItems.Single(item => item.Header?.ToString() == "Ping and UniFi Check")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            contextMenu.IsOpen = false;
            if (invalidIpReader.Online != "Bad IP" ||
                invalidIpReader.UnifiStatus != "Invalid reader IP" ||
                reader.UnifiStatus != "Matched")
            {
                throw new InvalidOperationException("Per-reader UniFi checks must reject invalid IPs and update only that reader.");
            }

            contextMenu.IsOpen = true;
            PumpLayout(host);
            menuItems.Single(item => item.Header?.ToString() == "Details")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            contextMenu.IsOpen = false;
            var contextDetails = Application.Current.Windows.OfType<ReaderDetailsWindow>().Single();
            if (!((TextBox)contextDetails.FindName("ReaderDetailsText")).Text.Contains(invalidIpReader.Description))
            {
                throw new InvalidOperationException("The reader context-menu Details action did not open the selected row.");
            }

            ((Button)contextDetails.FindName("CloseButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        finally
        {
            host.Content = null;
            host.Close();
            grid.ItemsSource = originalItemsSource;
            parent.Children.Insert(index, grid);
            main.ReaderRows.Remove(reader);
            main.ReaderRows.Remove(invalidIpReader);
        }
    }

    private static void CheckServiceMonitoring()
    {
        var path = Path.Combine(Path.GetTempPath(), $"embed-monitoring-test-{Guid.NewGuid():N}.json");
        try
        {
            var store = new ServiceMonitoringSettingsStore(path);
            if (store.Load().Count != 0)
                throw new InvalidOperationException("Monitoring should default to enabled.");
            store.Save(new[] { "ECSGenSvc" });
            if (!store.Load().Contains("ecsGENsvc"))
                throw new InvalidOperationException("Disabled monitoring was not saved case-insensitively.");
            store.Save(Array.Empty<string>());
            if (store.Load().Count != 0)
                throw new InvalidOperationException("Re-enabled monitoring was not saved.");
            File.WriteAllText(path, "null");
            try
            {
                store.Load();
                throw new InvalidOperationException("Invalid monitoring settings were accepted.");
            }

            catch (InvalidDataException) { }
            File.Delete(path);
            CheckServiceMonitoringUi(store);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }

        var row = new ServiceRow(new ServiceDefinition("example", "Example", "Test"));
        row.Update(new ServiceSnapshot("example", "Running", true));
        row.IsMonitoring = false;
        var version = row.MonitoringVersion;
        row.Update(new ServiceSnapshot("example", "Stopped", true));
        if (row.Status != "Monitoring off" || !row.CanRestart)
            throw new InvalidOperationException("Paused monitoring should hide status but permit actions.");
        row.IsMonitoring = true;
        if (row.Status != "Checking" || row.MonitoringVersion == version)
            throw new InvalidOperationException("Resuming monitoring did not reset the status.");
        row.Update(new ServiceSnapshot("example", "Stopped", true));
        if (row.Status != "Stopped")
            throw new InvalidOperationException("Resumed monitoring did not accept status.");
        row.Update(new ServiceSnapshot("example", "Not installed", false));
        if (row.IsMonitoring || !row.MonitoringRequested || row.CanToggleMonitoring || row.Status != "Not installed")
            throw new InvalidOperationException("A missing service should automatically stop monitoring.");
        row.Update(new ServiceSnapshot("example", "Running", true));
        if (!row.IsMonitoring || !row.CanToggleMonitoring || row.Status != "Running")
            throw new InvalidOperationException("Monitoring did not resume when the service appeared.");
        row.IsMonitoring = false;
        row.Update(new ServiceSnapshot("example", "Not installed", false));
        row.Update(new ServiceSnapshot("example", "Monitoring off", true));
        if (row.IsMonitoring || row.MonitoringRequested || row.Status != "Monitoring off")
            throw new InvalidOperationException("Reinstalled services must retain a manual monitoring opt-out.");
        var monitorOnly = new ServiceRow(new ServiceDefinition("remote", "Remote", "Test", MonitorOnly: true));
        monitorOnly.Update(new ServiceSnapshot("remote", "Running", true));
        monitorOnly.IsMonitoring = false;
        if (monitorOnly.CanRestart)
            throw new InvalidOperationException("Monitor-only services must not allow actions.");

    }

    private static void CheckServiceResourceMetrics()
    {
        var first = new ProcessSample(0, "created", 0, 16 * 1_048_576, 0, 0);
        var second = new ProcessSample(10 * Stopwatch.Frequency, "created", 100_000_000, 32 * 1_048_576,
            20 * 1_048_576, 5 * 1_048_576);
        var initial = ServiceResourceSampler.Calculate(42, first, null, 4);
        if (initial.CpuPercent is not null || initial.ReadMbPerSecond is not null || initial.MemoryMb != 16)
            throw new InvalidOperationException("The first resource sample should only show memory.");

        var metrics = ServiceResourceSampler.Calculate(42, second, first, 4);
        if (metrics.CpuPercent != 25 || metrics.MemoryMb != 32 ||
            metrics.ReadMbPerSecond != 2 || metrics.WriteMbPerSecond != 0.5)
            throw new InvalidOperationException("Service process resource rates were calculated incorrectly.");

        var reused = ServiceResourceSampler.Calculate(42, second with { CreationDate = "new" }, first, 4);
        if (reused.CpuPercent is not null || reused.ReadMbPerSecond is not null)
            throw new InvalidOperationException("A reused process ID must establish a new baseline.");

        var reset = ServiceResourceSampler.Calculate(42, first with { Timestamp = 20 * Stopwatch.Frequency }, second, 4);
        if (reset.CpuPercent is not null || reset.WriteMbPerSecond is not null)
            throw new InvalidOperationException("Decreasing process counters must not produce rates.");

        var row = new ServiceRow(new ServiceDefinition("example", "Example", "Test"));
        row.Update(new ServiceSnapshot("example", "Running", true, Metrics: metrics));
        if (!row.ResourceUsage.Contains("25.0") && !row.ResourceUsage.Contains("25,0"))
            throw new InvalidOperationException("Running service metrics were not displayed.");
        row.IsMonitoring = false;
        if (row.ResourceUsage.Contains("25.0") || row.ResourceUsage.Contains("25,0"))
            throw new InvalidOperationException("Paused monitoring retained stale service metrics.");
        row.IsMonitoring = true;
        row.Update(new ServiceSnapshot("example", "Stopped", true, Metrics: metrics));
        if (row.ResourceUsage.Contains("25.0") || row.ResourceUsage.Contains("25,0"))
            throw new InvalidOperationException("Stopped services must not display stale process metrics.");
    }

    private static void CheckServiceMonitoringUi(ServiceMonitoringSettingsStore store)
    {
        var main = new MainWindow(store);
        var row = main.Services.First(service => !service.MonitorOnly);
        row.Update(new ServiceSnapshot(row.Name, "Running", true));
        var source = (DataGrid)main.FindName("ServiceGrid");
        var grid = new DataGrid { ItemsSource = new[] { row }, AutoGenerateColumns = false, IsReadOnly = true };
        foreach (var column in source.Columns.OfType<DataGridTemplateColumn>())
            grid.Columns.Add(new DataGridTemplateColumn { Header = column.Header, CellTemplate = column.CellTemplate });
        var host = new Window { Content = grid, Width = 600, Height = 200, ShowInTaskbar = false };
        try
        {
            host.Show();
            PumpLayout(host);
            var visualRow = (DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(row);
            var buttons = Descendants(visualRow).OfType<Button>().Where(button => ReferenceEquals(button.Tag, row)).ToArray();
            if (!new[] { "Start", "Stop", "Restart" }.All(label => buttons.Any(button => Equals(button.Content, label) && button.IsEnabled)))
                throw new InvalidOperationException("Service action buttons were not displayed and enabled.");
            var monitor = Descendants(visualRow).OfType<CheckBox>().Single(checkBox => ReferenceEquals(checkBox.Tag, row));
            row.Update(new ServiceSnapshot(row.Name, "Not installed", false));
            PumpLayout(host);
            if (monitor.IsChecked != false || monitor.IsEnabled || row.Status != "Not installed")
                throw new InvalidOperationException("A missing service did not disable its monitoring switch.");
            row.Update(new ServiceSnapshot(row.Name, "Running", true));
            PumpLayout(host);
            if (monitor.IsChecked != true || !monitor.IsEnabled)
                throw new InvalidOperationException("An installed service did not restore its monitoring switch.");
            monitor.IsChecked = false;
            monitor.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            PumpLayout(host);
            if (monitor.IsChecked != false || row.IsMonitoring || buttons.Any(button => !button.IsEnabled) ||
                !store.Load().Contains(row.Name) || row.Status != "Monitoring off")
                throw new InvalidOperationException("Monitoring switch or paused actions are incorrect.");
            var group = main.GroupSummaries.Single(item => item.Group == row.Group);
            if (group.Total != main.Services.Count(item => item.Group == row.Group && item.IsMonitoring) ||
                ((TextBlock)main.FindName("RunningCount")).Text != "0")
                throw new InvalidOperationException("Paused service was included in health summaries.");
            var reloaded = new MainWindow(store);
            try
            {
                var savedRow = reloaded.Services.Single(item => item.Name == row.Name);
                if (savedRow.IsMonitoring || savedRow.Status != "Monitoring off")
                    throw new InvalidOperationException("Saved monitoring state was not restored.");
            }
            finally { reloaded.Close(); }
        }
        finally { host.Close(); main.Close(); }
    }

    private static void CheckBranding(MainWindow main)
    {
        if (main.Title != "EMBED Dashboard" ||
            main.DashboardTitle != $"EMBED Dashboard - v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}" ||
            FileVersionInfo.GetVersionInfo(typeof(MainWindow).Assembly.Location).ProductName != "EMBED Dashboard")
            throw new InvalidOperationException("Dashboard title or version is incorrect.");
    }

    private static void CheckSupportSnapshot(MainWindow main)
    {
        CheckBranding(main);
        if (((Button)main.FindName("SupportSnapshotButton")).Content.ToString() != "Snapshot")
            throw new InvalidOperationException("Snapshot button is missing.");
        CheckSupportSnapshotArchive();
    }

    private static void CheckSupportSnapshotArchive()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"embed-support-test-{Guid.NewGuid():N}");
        var root = Path.Combine(directory, "ECS7");
        var dashboard = Path.Combine(root, "Dashboard");
        var output = Path.Combine(directory, "snapshots");
        Directory.CreateDirectory(dashboard);
        Directory.CreateDirectory(output);
        var log = Path.Combine(root, "server.log");
        var excludedLog = Path.Combine(dashboard, "private.log");
        var old = Path.Combine(output, "Snapshot_TEST_20200101_010101.zip");
        var unrelated = Path.Combine(output, "Snapshot_manual.zip");
        string? created = null;
        string? ageTest = null;
        try
        {
            File.WriteAllLines(log, Enumerable.Range(0, 3002).Select(index => $"line-{index}"));
            File.WriteAllText(excludedLog, "must not be included");
            File.WriteAllText(old, "old");
            File.SetLastWriteTime(old, DateTime.Now.AddDays(-30));
            File.WriteAllText(unrelated, "keep");
            var data = new SupportSnapshotData("2.27.1", "127.0.0.1,1", "test",
                [new SupportServiceRow("Example \"quoted\"", "example", "Core", "Running", "On", "")],
                [new HistoryEntry(DateTime.Now, "Example", "Core", "Stopped", "Running", "test")],
                [new SupportDeviceRow("TEST", "Online", "10.0.0.1", "", "", "")]);
            var collectors = new Dictionary<string, Func<string>>
            {
                ["02_Service_Details.txt"] = () => "service details",
                ["03_System.txt"] = () => "system",
                ["04_Event_Errors_24h.txt"] = () => "events",
                ["05_EMBED_SQL_Events_7d.txt"] = () => "events",
                ["06_SQL.txt"] = () => throw new InvalidOperationException("test SQL unavailable"),
                ["07_Listening_Ports.txt"] = () => "ports",
                ["08_EMBED_Versions.txt"] = () => "versions"
            };
            var result = new SupportSnapshotService().Create(data, 1, 0, root, output, collectors);
            created = result.Path;
            if (!File.Exists(created) || File.Exists(old) || !File.Exists(unrelated))
                throw new InvalidOperationException("Support snapshot retention removed the wrong files.");
            using var archive = ZipFile.OpenRead(created);
            var names = archive.Entries.Select(entry => entry.FullName).ToArray();
            foreach (var name in new[] { "00_README.txt", "01_Services.csv", "02_Service_Details.txt",
                         "03_System.txt", "04_Event_Errors_24h.txt", "05_EMBED_SQL_Events_7d.txt",
                         "06_SQL.txt", "07_Listening_Ports.txt", "08_EMBED_Versions.txt",
                         "09_History.csv", "10_Devices.csv", "Logs/01_server.log" })
                if (!names.Contains(name)) throw new InvalidOperationException($"Snapshot section missing: {name}");
            using (var readme = new StreamReader(archive.GetEntry("00_README.txt")!.Open()))
                if (!readme.ReadLine()!.Equals("EMBED Dashboard support snapshot", StringComparison.Ordinal))
                    throw new InvalidOperationException("Support snapshot must use the current dashboard name.");
            if (names.Any(name => name.Contains("private.log")))
                throw new InvalidOperationException("Dashboard data should not be included as an EMBED log.");
            using var logReader = new StreamReader(archive.GetEntry("Logs/01_server.log")!.Open());
            var logText = logReader.ReadToEnd();
            if (logText.Contains("line-0\n") || !logText.Contains("line-2") || !logText.Contains("line-3001"))
                throw new InvalidOperationException("Snapshot log tail was not limited to 3,000 lines.");
            using var servicesReader = new StreamReader(archive.GetEntry("01_Services.csv")!.Open());
            if (!servicesReader.ReadToEnd().Contains("Example \"\"quoted\"\""))
                throw new InvalidOperationException("Snapshot CSV did not escape service names.");
            if (!result.Warnings.Any(warning => warning.Contains("test SQL unavailable")) ||
                !names.Contains("Warnings.txt"))
                throw new InvalidOperationException("Snapshot collection failures were not included.");
            File.WriteAllText(old, "old");
            File.SetLastWriteTime(old, DateTime.Now.AddDays(-30));
            ageTest = SupportSnapshotService.WriteArchive(output,
                new Dictionary<string, string> { ["test.txt"] = "test" }, [], 100, 14).Path;
            if (File.Exists(old) || !File.Exists(created) || !File.Exists(unrelated))
                throw new InvalidOperationException("Support snapshot age retention removed the wrong files.");
        }
        finally
        {
            if (created is not null && File.Exists(created)) File.Delete(created);
            if (ageTest is not null && File.Exists(ageTest)) File.Delete(ageTest);
            if (File.Exists(old)) File.Delete(old);
            File.Delete(unrelated);
            File.Delete(excludedLog);
            File.Delete(log);
            Directory.Delete(output);
            Directory.Delete(dashboard);
            Directory.Delete(root);
            Directory.Delete(directory);
        }
    }

    private static void CheckServerLogs(MainWindow main)
    {
        var tabs = (TabControl)main.FindName("LogProgramTabs");
        var list = (ListBox)main.FindName("LogFiles");
        if (tabs.Items.Count != 11 || !((TabItem)tabs.Items[4]).Header.ToString()!.StartsWith("KIOSK Service"))
            throw new InvalidOperationException("Server log program tabs were not initialized.");
        tabs.SelectedIndex = 4;
        if (list.Items.Count != 0) throw new InvalidOperationException("Unexpected files before scanning.");
        ((ComboBox)main.FindName("LogSeverity")).SelectedIndex = 1;
        ((ComboBox)main.FindName("LogTime")).SelectedIndex = 1;
        tabs.SelectedIndex = 0;
        var fixture = new ListBox { ItemContainerStyle = list.ItemContainerStyle };
        fixture.Items.Add("selected.log");
        var host = new Window { Content = fixture, Width = 400, Height = 200, ShowInTaskbar = false };
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        try
        {
            host.Show();
            fixture.SelectedIndex = 0;
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                var item = (ListBoxItem)fixture.ItemContainerGenerator.ContainerFromIndex(0);
                AssertBrush(item.Foreground, "TextPrimary", "Selected log file text");
                var border = Descendants(item).OfType<Border>().First();
                AssertBrush(border.Background, "SelectedBackground", "Selected log file background");
            }
        }
        finally { host.Close(); ThemeManager.Apply(Application.Current, initialTheme); }
    }

    private static void CheckAccessPointDetailsColors(MainWindow main)
    {
        var expander = (Expander)main.FindName("AccessPointDetails");
        var parent = (Grid)expander.Parent;
        var index = parent.Children.IndexOf(expander);
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        parent.Children.Remove(expander);
        var host = new Window { Content = expander, Width = 800, Height = 300, ShowInTaskbar = false };
        try
        {
            host.Show();
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                AssertBrush(expander.Foreground, "TextPrimary", "AP details foreground");
                var header = Descendants(expander).OfType<ToggleButton>().First();
                AssertBrush(header.Foreground, "TextPrimary", "AP details header");
                var label = Descendants(expander).OfType<TextBlock>().First(item => item.Text == "Firmware: ");
                AssertBrush(label.Foreground, "TextPrimary", "AP details label");
                var value = Descendants(expander).OfType<TextBlock>().First(item => item.Text == "N/A");
                AssertBrush(value.Foreground, "TextPrimary", "AP details value");
            }
        }
        finally
        {
            host.Content = null;
            host.Close();
            parent.Children.Insert(index, expander);
            ThemeManager.Apply(Application.Current, initialTheme);
        }
    }

    private static void CheckDeviceRowDetails(MainWindow main)
    {
        var source = (DataGrid)main.FindName("DevicesGrid");
        var initialTheme = (DashboardTheme)((ComboBox)main.FindName("ThemeSelector")).SelectedIndex;
        var first = new DeviceRow("SMOKE-ONE", "10.0.0.1", "");
        var second = new DeviceRow("SMOKE-TWO", "10.0.0.2", "");
        var grid = new DataGrid
        {
            ItemsSource = new[] { first, second },
            RowDetailsTemplate = source.RowDetailsTemplate,
            RowDetailsVisibilityMode = DataGridRowDetailsVisibilityMode.VisibleWhenSelected,
            AutoGenerateColumns = true,
            IsReadOnly = true
        };
        var combo = new ComboBox();
        combo.Items.Add(new ComboBoxItem { Content = "Dark" });
        combo.Items.Add(new ComboBoxItem { Content = "Light" });
        combo.SelectedIndex = 0;
        var focusButton = new Button { Content = "Other control" };
        var panel = new DockPanel();
        DockPanel.SetDock(combo, Dock.Top);
        DockPanel.SetDock(focusButton, Dock.Top);
        panel.Children.Add(combo);
        panel.Children.Add(focusButton);
        panel.Children.Add(grid);
        var host = new Window { Content = panel, Width = 800, Height = 400, ShowInTaskbar = false };
        try
        {
            host.Show();
            grid.SelectedItem = first;
            PumpLayout(host);
            AssertDetails(grid, first);
            foreach (var theme in new[] { DashboardTheme.Dark, DashboardTheme.Light })
            {
                ThemeManager.Apply(Application.Current, theme);
                PumpLayout(host);
                var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(first);
                var cell = Descendants(row).OfType<DataGridCell>().First(item => item.IsSelected);
                cell.Focus();
                PumpLayout(host);
                AssertSelectionColors(cell);
                focusButton.Focus();
                PumpLayout(host);
                AssertSelectionColors(cell);
                var toggle = Descendants(combo).OfType<ToggleButton>().First();
                var selectedText = Descendants(toggle).OfType<TextBlock>().First(item => item.Text == "Dark");
                AssertBrush(selectedText.Foreground, "TextPrimary", "Selected combo box text");
            }
            first.CurrentIp = "10.0.0.9";
            PumpLayout(host);
            AssertDetails(grid, first);
            grid.SelectedItem = second;
            PumpLayout(host);
            AssertDetails(grid, second);
        }
        finally { host.Close(); ThemeManager.Apply(Application.Current, initialTheme); }
    }

    private static void CheckApSshLogin()
    {
        var path = Path.Combine(Path.GetTempPath(), $"embed-ap-login-{Guid.NewGuid():N}.dat");
        var store = new UnifiApSshLoginStore(path);
        const string username = "example-ssh-user";
        const string password = "example-password-not-plaintext";
        var ap = new AccessPointRow("198.18.6.10", "Example AP", "");
        try
        {
            if (store.Load() is not null)
                throw new InvalidOperationException("A missing SSH login should not load.");
            var oldApiKey = Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes("example-api-key"),
                Encoding.UTF8.GetBytes("EMBED Services Dashboard UniFi API key"), DataProtectionScope.CurrentUser));
            if (ReaderNetworkSettingsStore.DecryptApiKey(oldApiKey) != "example-api-key")
                throw new InvalidOperationException("Existing protected UniFi API keys must remain readable.");

            var dialog = new UnifiApCollectionWindow([ap], store);
            ((ListBox)dialog.FindName("AccessPointsList")).SelectedIndex = 0;
            ((TextBox)dialog.FindName("UsernameInput")).Text = username;
            ((PasswordBox)dialog.FindName("SecretInput")).Password = password;
            ((CheckBox)dialog.FindName("RememberLoginInput")).IsChecked = true;
            StartApDialog(dialog);
            var encrypted = File.ReadAllText(path);
            if (encrypted.Contains(username) || encrypted.Contains(password) ||
                store.Load() != new UnifiApSshLogin(username, password, false, ""))
                throw new InvalidOperationException("SSH login must be encrypted and reload for the current Windows user.");

            var reopened = new UnifiApCollectionWindow([ap], store);
            if (((TextBox)reopened.FindName("UsernameInput")).Text != username ||
                ((PasswordBox)reopened.FindName("SecretInput")).Password != password ||
                ((CheckBox)reopened.FindName("RememberLoginInput")).IsChecked != true)
                throw new InvalidOperationException("The saved SSH login must populate the collection dialog.");
            ((ListBox)reopened.FindName("AccessPointsList")).SelectedIndex = 0;
            ((CheckBox)reopened.FindName("RememberLoginInput")).IsChecked = false;
            StartApDialog(reopened);
            if (store.Load() is not null)
                throw new InvalidOperationException("Clearing the remember option must remove the saved login on start.");

            var keyLogin = new UnifiApSshLogin(username, "", true, @"C:\example\id_ed25519");
            store.Save(keyLogin);
            if (store.Load() != keyLogin || File.ReadAllText(path).Contains(keyLogin.KeyPath))
                throw new InvalidOperationException("A private-key login and its empty passphrase must be saved securely.");
            var removeDialog = new UnifiApCollectionWindow([ap], store);
            ((Button)removeDialog.FindName("RemoveSavedLoginButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (store.Load() is not null || ((PasswordBox)removeDialog.FindName("SecretInput")).Password.Length != 0 ||
                ((CheckBox)removeDialog.FindName("RememberLoginInput")).IsChecked != false)
                throw new InvalidOperationException("Removing a saved login must clear the stored and displayed credentials.");
            removeDialog.Close();

            File.WriteAllText(path, "invalid encrypted data!");
            var invalidDialog = new UnifiApCollectionWindow([ap], store);
            if (!((TextBlock)invalidDialog.FindName("StatusText")).Text.Contains("Could not load saved SSH login"))
                throw new InvalidOperationException("Unreadable saved SSH credentials must be reported.");
            ((Button)invalidDialog.FindName("RemoveSavedLoginButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            invalidDialog.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void StartApDialog(UnifiApCollectionWindow dialog)
    {
        string? failure = null;
        dialog.Dispatcher.BeginInvoke(new Action(() =>
        {
            ((Button)dialog.FindName("StartCollectionButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (dialog.IsVisible)
            {
                failure = ((TextBlock)dialog.FindName("StatusText")).Text;
                dialog.Close();
            }
        }));
        if (dialog.ShowDialog() != true)
            throw new InvalidOperationException($"Could not start AP collection dialog: {failure}");
    }

    private static void AssertSelectionColors(DataGridCell cell)
    {
        AssertBrush(cell.Background, "SelectedBackground", "Selected cell background");
        AssertBrush(cell.Foreground, "TextPrimary", "Selected cell text");
    }

    private static void AssertBrush(Brush actual, string key, string description)
    {
        if (actual is not SolidColorBrush actualBrush ||
            Application.Current.Resources[key] is not SolidColorBrush expected || actualBrush.Color != expected.Color)
            throw new InvalidOperationException($"{description} did not use {key}.");
    }

    private static void PumpLayout(Window window)
    {
        window.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private static void AssertDetails(DataGrid grid, DeviceRow expected)
    {
        var row = grid.ItemContainerGenerator.ContainerFromItem(expected) as DataGridRow
            ?? throw new InvalidOperationException("Selected device row was not generated.");
        var text = Descendants(row).OfType<TextBlock>()
            .FirstOrDefault(block => block.Inlines.OfType<Run>().Any(run => run.Text == expected.Name))
            ?? throw new InvalidOperationException("Device row details were not displayed.");
        var runs = text.Inlines.OfType<Run>().Select(run => run.Text).ToArray();
        if (!runs.Contains(expected.CurrentIp) || !runs.Contains(expected.LastKnownIp))
            throw new InvalidOperationException("Device row details did not reflect the selected device.");
        var buttons = Descendants(row).OfType<Button>().Where(button => ReferenceEquals(button.Tag, expected)).ToArray();
        if (buttons.Length != 7)
            throw new InvalidOperationException("Device row actions were not bound to the selected device.");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void AssertCount(TextBlock count, string expected)
    {
        if (count.Text != expected)
        {
            throw new InvalidOperationException($"Expected '{expected}', got '{count.Text}'.");
        }
    }
}
