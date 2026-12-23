using System.Text.Json;
using System.Windows;
using EmbedDashboard.Models;

namespace EmbedDashboard;

public partial class AccessPointDetailsWindow : Window
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    public AccessPointDetailsWindow(AccessPointRow accessPoint)
    {
        InitializeComponent();
        AccessPointTitleText.Text = $"{Display(accessPoint.Name)} ({accessPoint.Ip})";
        AccessPointSummaryText.Text = string.Join(Environment.NewLine,
            $"Ping status: {Display(accessPoint.Status)}",
            $"Ping: {Display(accessPoint.Ping)}",
            $"UniFi match: {Display(accessPoint.UnifiMatch)}",
            $"Last seen: {Display(accessPoint.LastSeen)}",
            $"Since: {Display(accessPoint.Since)}");

        if (accessPoint.Unifi is not { } unifi)
        {
            UniFiRawDataText.Text =
                "No UniFi data is cached for this access point. Use Check UniFi, then double-click the row again.";
            return;
        }

        AccessPointSummaryText.Text += Environment.NewLine + string.Join(Environment.NewLine,
            $"UniFi name: {Display(unifi.Name)}",
            $"Model: {Display(unifi.Model)}",
            $"Firmware: {Display(unifi.Firmware)}",
            $"State: {Display(unifi.State)}",
            $"Uptime: {Display(unifi.Uptime)}",
            $"CPU: {Display(unifi.Cpu)}",
            $"Memory: {Display(unifi.Memory)}",
            $"Uplink: {Display(unifi.Traffic)}",
            $"2.4 GHz: {Display(unifi.Radio24)}",
            $"5 GHz: {Display(unifi.Radio5)}",
            $"Radio TX retries: {Display(unifi.Retries)}",
            $"Configured SSIDs / VLANs: {Display(unifi.Networks)}");

        if (string.IsNullOrWhiteSpace(unifi.RawApiJson))
        {
            UniFiRawDataText.Text = "Raw UniFi API data is not available for this result.";
            return;
        }

        using var rawData = JsonDocument.Parse(unifi.RawApiJson);
        UniFiRawDataText.Text = JsonSerializer.Serialize(rawData.RootElement, IndentedJson);
    }

    private static string Display(string value) =>
        string.IsNullOrWhiteSpace(value) ? "N/A" : value;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
