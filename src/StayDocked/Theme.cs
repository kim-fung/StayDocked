using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace StayDocked;

/// <summary>Follows the Windows light or dark setting and the user's accent colour.</summary>
internal static class Theme
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AccentKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";

    private static readonly int WindowsBuild =
        int.TryParse(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string, out var build) ? build : 0;

    internal static bool AppsDark => Registry.GetValue(Personalize, "AppsUseLightTheme", 1) is 0;
    internal static bool TaskbarDark => Registry.GetValue(Personalize, "SystemUsesLightTheme", 1) is 0;
    internal static bool HasBackdrop => WindowsBuild >= 22621 && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession && RenderCapability.Tier >> 16 > 0;

    internal static Color Accent(bool dark)
    {
        // The palette holds eight RGBA colours from lightest to darkest around the chosen accent.
        if (Registry.GetValue(AccentKey, "AccentPalette", null) is byte[] p && p.Length >= 32)
        {
            var i = dark ? 4 : 16;
            return Color.FromRgb(p[i], p[i + 1], p[i + 2]);
        }
        return dark ? Color.FromRgb(0x60, 0xCD, 0xFF) : Color.FromRgb(0x00, 0x5F, 0xB8);
    }

    internal static void Apply(ResourceDictionary target, bool dark, bool backdrop)
    {
        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            target[key] = brush;
        }
        void Pair(string key, string light, string darkValue) => Set(key, (Color)ColorConverter.ConvertFromString(dark ? darkValue : light));

        if (SystemParameters.HighContrast)
        {
            foreach (var key in new[] { "Bg", "Solid", "Card", "Ctl", "Screen", "App", "Warn" }) Set(key, SystemColors.WindowColor);
            foreach (var key in new[] { "Text", "Dim", "Line", "Edge", "Ink", "WarnLine", "WarnIcon" }) Set(key, SystemColors.WindowTextColor);
            foreach (var key in new[] { "Accent", "Hover", "Press", "Tint" }) Set(key, SystemColors.HighlightColor);
            Set("OnAccent", SystemColors.HighlightTextColor);
            Set("HoverText", SystemColors.HighlightTextColor);
            return;
        }

        Pair("Solid", "#F3F3F3", "#2B2B2B");
        if (backdrop) Pair("Bg", "#66F3F3F3", "#662B2B2B");
        else Pair("Bg", "#F3F3F3", "#2B2B2B");
        Pair("Text", "#1B1B1B", "#FFFFFF");
        Pair("HoverText", "#1B1B1B", "#FFFFFF");
        Pair("Dim", "#5A5A5A", "#C8C8C8");
        Pair("Card", "#B8FFFFFF", "#0EFFFFFF");
        Pair("Line", "#14000000", "#16FFFFFF");
        Pair("Edge", "#29000000", "#29FFFFFF");
        Pair("Ctl", "#CCFFFFFF", "#11FFFFFF");
        Pair("Hover", "#0C000000", "#12FFFFFF");
        Pair("Press", "#14000000", "#0AFFFFFF");
        Pair("Screen", "#DFE6EE", "#1B2027");
        Pair("App", "#FFFFFF", "#272727");
        Pair("Ink", "#CBD2DA", "#454B53");
        Pair("Warn", "#FFF4CE", "#433519");
        Pair("WarnLine", "#E6D28A", "#5F4D26");
        Pair("WarnIcon", "#805600", "#FCE100");
        var accent = Accent(dark);
        Set("Accent", accent);
        Set("Tint", Color.FromArgb(0x28, accent.R, accent.G, accent.B));
        Set("OnAccent", 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B > 140 ? Color.FromRgb(0, 0x18, 0x26) : Colors.White);
    }
}
