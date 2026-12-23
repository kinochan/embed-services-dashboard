using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace EmbedDashboard.Services;

public static class ThemeManager
{
    private sealed record Palette(
        string WindowBackground,
        string PanelBackground,
        string PanelSurface,
        string PanelAlternating,
        string ControlBackground,
        string ControlHover,
        string ControlBorder,
        string GridLine,
        string HeaderBackground,
        string SelectedBackground,
        string TextPrimary,
        string TextSecondary,
        string Accent,
        string Running,
        string Stopped,
        string Other,
        string History);

    private static readonly Palette DarkPalette = new(
        "#1E1E2E", "#181825", "#242436", "#29293B",
        "#313244", "#45475A", "#585B70", "#45475A",
        "#242436", "#45475A", "#CDD6F4", "#A6ADC8",
        "#89B4FA", "#A6E3A1", "#F38BA8", "#F9E2AF", "#CBA6F7");

    private static readonly Palette LightPalette = new(
        "#F3F4F8", "#FFFFFF", "#F1F2F6", "#E8EAF0",
        "#FFFFFF", "#E9EDF5", "#C8CEDA", "#D7DBE5",
        "#ECEEF4", "#DCE6FA", "#202333", "#5E6577",
        "#3459A5", "#237A42", "#B4233B", "#8A5A00", "#7042A0");

    public static DashboardTheme GetEffectiveTheme(DashboardTheme theme) =>
        theme == DashboardTheme.System ? GetSystemTheme() : theme;

    public static void Apply(Application application, DashboardTheme theme)
    {
        var palette = GetEffectiveTheme(theme) == DashboardTheme.Light ? LightPalette : DarkPalette;
        SetBrush(application, "WindowBackground", palette.WindowBackground);
        SetBrush(application, "PanelBackground", palette.PanelBackground);
        SetBrush(application, "PanelSurface", palette.PanelSurface);
        SetBrush(application, "PanelAlternating", palette.PanelAlternating);
        SetBrush(application, "ControlBackground", palette.ControlBackground);
        SetBrush(application, "ControlHover", palette.ControlHover);
        SetBrush(application, "ControlBorder", palette.ControlBorder);
        SetBrush(application, "GridLine", palette.GridLine);
        SetBrush(application, "HeaderBackground", palette.HeaderBackground);
        SetBrush(application, "SelectedBackground", palette.SelectedBackground);
        SetBrush(application, "TextPrimary", palette.TextPrimary);
        SetBrush(application, "TextSecondary", palette.TextSecondary);
        SetBrush(application, "Accent", palette.Accent);
        SetBrush(application, "RunningColor", palette.Running);
        SetBrush(application, "StoppedColor", palette.Stopped);
        SetBrush(application, "OtherColor", palette.Other);
        SetBrush(application, "HistoryColor", palette.History);
    }

    private static DashboardTheme GetSystemTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int { } useLightTheme && useLightTheme != 0
            ? DashboardTheme.Light
            : DashboardTheme.Dark;
    }

    private static void SetBrush(Application application, string key, string color)
    {
        var parsedColor = (Color)ColorConverter.ConvertFromString(color);
        application.Resources[key] = new SolidColorBrush(parsedColor);
    }
}
