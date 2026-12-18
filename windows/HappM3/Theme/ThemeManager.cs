using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HappM3.Core;
using Microsoft.Win32;

namespace HappM3.Theme;

public static class ThemeManager
{
    public static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int v) return v == 0;
        }
        catch
        {
        }
        return false;
    }

    public static bool ResolveDark(string themeMode)
    {
        if (themeMode == "dark") return true;
        if (themeMode == "light") return false;
        return IsSystemDark();
    }

    public static void Apply(string themeMode, string seedHex)
    {
        var app = Application.Current;
        if (app == null) return;
        var map = BuildScheme(seedHex, ResolveDark(themeMode));
        foreach (var (key, hex) in map)
        {
            var brush = new SolidColorBrush(ParseColor(hex));
            brush.Freeze();
            app.Resources[key] = brush;
        }
    }

    public static Color ParseColor(string hex)
    {
        var norm = ColorUtil.NormalizeHex(hex) ?? "#6750A4";
        return Color.FromRgb(
            byte.Parse(norm.AsSpan(1, 2), NumberStyles.HexNumber),
            byte.Parse(norm.AsSpan(3, 2), NumberStyles.HexNumber),
            byte.Parse(norm.AsSpan(5, 2), NumberStyles.HexNumber));
    }

    private static string H(double h, double s, double l) =>
        ColorUtil.HslToHex(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1));

    public static Dictionary<string, string> BuildScheme(string seedHex, bool dark)
    {
        var (h, s0, _) = ColorUtil.HexToHsl(seedHex);
        var s = Math.Clamp(s0, 0.35, 0.9);
        var h2 = h + 60;
        var map = new Dictionary<string, string>();

        if (!dark)
        {
            map["Primary"] = H(h, s, 0.40);
            map["OnPrimary"] = "#FFFFFF";
            map["PrimaryContainer"] = H(h, Math.Min(s, 0.75), 0.90);
            map["OnPrimaryContainer"] = H(h, Math.Min(s, 0.85), 0.15);
            map["Secondary"] = H(h, Math.Clamp(s * 0.5, 0.12, 0.45), 0.40);
            map["OnSecondary"] = "#FFFFFF";
            map["SecondaryContainer"] = H(h, Math.Clamp(s * 0.45, 0.15, 0.45), 0.90);
            map["OnSecondaryContainer"] = H(h, Math.Clamp(s * 0.55, 0.18, 0.55), 0.16);
            map["Tertiary"] = H(h2, s * 0.85, 0.40);
            map["OnTertiary"] = "#FFFFFF";
            map["TertiaryContainer"] = H(h2, s * 0.7, 0.90);
            map["OnTertiaryContainer"] = H(h2, s * 0.8, 0.16);
            map["Error"] = "#B3261E";
            map["OnError"] = "#FFFFFF";
            map["ErrorContainer"] = "#F9DEDC";
            map["OnErrorContainer"] = "#410E0B";
            map["Background"] = H(h, Math.Min(s * 0.28, 0.22), 0.985);
            map["OnBackground"] = H(h, Math.Min(s * 0.35, 0.30), 0.11);
            map["Surface"] = H(h, Math.Min(s * 0.28, 0.22), 0.985);
            map["OnSurface"] = H(h, Math.Min(s * 0.35, 0.30), 0.11);
            map["SurfaceVariant"] = H(h, Math.Min(s * 0.35, 0.35), 0.90);
            map["OnSurfaceVariant"] = H(h, Math.Min(s * 0.28, 0.28), 0.31);
            map["Outline"] = H(h, Math.Min(s * 0.2, 0.2), 0.50);
            map["OutlineVariant"] = H(h, Math.Min(s * 0.25, 0.25), 0.80);
            map["SurfaceBright"] = H(h, Math.Min(s * 0.22, 0.2), 0.99);
            map["SurfaceDim"] = H(h, Math.Min(s * 0.3, 0.28), 0.87);
            map["SurfaceContainerLowest"] = "#FFFFFF";
            map["SurfaceContainerLow"] = H(h, Math.Min(s * 0.3, 0.28), 0.965);
            map["SurfaceContainer"] = H(h, Math.Min(s * 0.3, 0.28), 0.94);
            map["SurfaceContainerHigh"] = H(h, Math.Min(s * 0.3, 0.28), 0.915);
            map["SurfaceContainerHighest"] = H(h, Math.Min(s * 0.3, 0.28), 0.89);
            map["InverseSurface"] = H(h, Math.Min(s * 0.35, 0.3), 0.20);
            map["InverseOnSurface"] = H(h, Math.Min(s * 0.25, 0.25), 0.95);
            map["PrimaryHover"] = H(h, s, 0.34);
            map["SecondaryContainerHover"] = H(h, Math.Clamp(s * 0.45, 0.15, 0.45), 0.86);
            map["SurfaceHover"] = H(h, Math.Min(s * 0.3, 0.28), 0.925);
            map["StatusGood"] = "#146C2E";
            map["StatusWarn"] = "#8B5000";
            map["PingGoodBg"] = H(135, 0.45, 0.90);
            map["PingGoodFg"] = H(135, 0.6, 0.25);
            map["PingWarnBg"] = H(35, 0.9, 0.88);
            map["PingWarnFg"] = H(35, 0.9, 0.30);
            map["PingBadBg"] = "#F9DEDC";
            map["PingBadFg"] = "#410E0B";
        }
        else
        {
            map["Primary"] = H(h, Math.Min(s, 0.8), 0.78);
            map["OnPrimary"] = H(h, s, 0.18);
            map["PrimaryContainer"] = H(h, s * 0.85, 0.30);
            map["OnPrimaryContainer"] = H(h, Math.Min(s * 0.8, 0.85), 0.92);
            map["Secondary"] = H(h, Math.Clamp(s * 0.45, 0.15, 0.4), 0.78);
            map["OnSecondary"] = H(h, Math.Clamp(s * 0.45, 0.15, 0.4), 0.18);
            map["SecondaryContainer"] = H(h, Math.Clamp(s * 0.45, 0.18, 0.45), 0.28);
            map["OnSecondaryContainer"] = H(h, Math.Clamp(s * 0.45, 0.15, 0.45), 0.92);
            map["Tertiary"] = H(h2, s * 0.75, 0.78);
            map["OnTertiary"] = H(h2, s * 0.75, 0.18);
            map["TertiaryContainer"] = H(h2, s * 0.7, 0.30);
            map["OnTertiaryContainer"] = H(h2, s * 0.7, 0.92);
            map["Error"] = "#F2B8B5";
            map["OnError"] = "#601410";
            map["ErrorContainer"] = "#8C1D18";
            map["OnErrorContainer"] = "#F9DEDC";
            map["Background"] = H(h, Math.Min(s * 0.3, 0.25), 0.075);
            map["OnBackground"] = H(h, Math.Min(s * 0.2, 0.2), 0.92);
            map["Surface"] = H(h, Math.Min(s * 0.3, 0.25), 0.075);
            map["OnSurface"] = H(h, Math.Min(s * 0.2, 0.2), 0.92);
            map["SurfaceVariant"] = H(h, Math.Min(s * 0.3, 0.25), 0.28);
            map["OnSurfaceVariant"] = H(h, Math.Min(s * 0.2, 0.2), 0.78);
            map["Outline"] = H(h, Math.Min(s * 0.22, 0.22), 0.60);
            map["OutlineVariant"] = H(h, Math.Min(s * 0.25, 0.25), 0.32);
            map["SurfaceBright"] = H(h, Math.Min(s * 0.3, 0.25), 0.30);
            map["SurfaceDim"] = H(h, Math.Min(s * 0.3, 0.25), 0.075);
            map["SurfaceContainerLowest"] = H(h, Math.Min(s * 0.3, 0.25), 0.045);
            map["SurfaceContainerLow"] = H(h, Math.Min(s * 0.3, 0.25), 0.11);
            map["SurfaceContainer"] = H(h, Math.Min(s * 0.3, 0.25), 0.14);
            map["SurfaceContainerHigh"] = H(h, Math.Min(s * 0.3, 0.25), 0.17);
            map["SurfaceContainerHighest"] = H(h, Math.Min(s * 0.3, 0.25), 0.21);
            map["InverseSurface"] = H(h, Math.Min(s * 0.3, 0.25), 0.90);
            map["InverseOnSurface"] = H(h, Math.Min(s * 0.3, 0.25), 0.16);
            map["PrimaryHover"] = H(h, Math.Min(s, 0.8), 0.84);
            map["SecondaryContainerHover"] = H(h, Math.Clamp(s * 0.45, 0.18, 0.45), 0.34);
            map["SurfaceHover"] = H(h, Math.Min(s * 0.3, 0.25), 0.19);
            map["StatusGood"] = "#7ADB8F";
            map["StatusWarn"] = "#FFB86B";
            map["PingGoodBg"] = H(135, 0.35, 0.22);
            map["PingGoodFg"] = H(135, 0.55, 0.80);
            map["PingWarnBg"] = H(35, 0.45, 0.24);
            map["PingWarnFg"] = H(35, 0.9, 0.82);
            map["PingBadBg"] = "#8C1D18";
            map["PingBadFg"] = "#F9DEDC";
        }
        return map;
    }
}
