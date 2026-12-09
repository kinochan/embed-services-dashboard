using System.Windows;
using EmbedDashboard.Models;

namespace EmbedDashboard;

public partial class ReaderDetailsWindow : Window
{
    public ReaderDetailsWindow(ReaderRow reader, string database)
    {
        InitializeComponent();
        ReaderDetailsText.Text = string.Join(Environment.NewLine,
            $"Database: {Display(database)}",
            $"Description: {Display(reader.Description)}",
            $"Type: {Display(reader.Type)}",
            $"Game ID: {Display(reader.GameId)}",
            $"Location ID: {Display(reader.LocationId)}",
            $"Reader ID: {Display(reader.ReaderId)}",
            $"IP address: {Display(reader.Ip)}",
            $"Paused: {Display(reader.Paused)}",
            $"Online: {Display(reader.Online)}",
            $"Retired: {(reader.Retired ? "Yes" : "No")}",
            $"Last communications: {Display(reader.LastComms)}",
            "",
            "UniFi",
            $"Match status: {Display(reader.UnifiStatus)}",
            $"Access point: {Display(reader.UnifiAp)}",
            $"Reader MAC: {Display(reader.UnifiMac)}",
            $"AP channel: {Display(reader.UnifiApChannel)}",
            $"AP Firmware Version: {Display(reader.UnifiApFirmware)}",
            $"AP uptime: {Display(reader.UnifiApUptime)}",
            $"AP radio TX retries: {Display(reader.UnifiApRetries)}",
            $"AP radio TX errors: {Display(reader.UnifiApErrors)}",
            $"Network: {Display(reader.UnifiNetwork)}"
            );
    }

    private static string Display(string value) =>
        string.IsNullOrWhiteSpace(value) ? "N/A" : value;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
