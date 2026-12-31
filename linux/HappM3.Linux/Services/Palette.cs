using Avalonia.Media;
using Avalonia.Media.Immutable;
using HappM3.Core;

namespace HappM3.Linux.Services;

public sealed class Palette
{
    private readonly Dictionary<string, Color> _colors;
    private readonly Dictionary<string, IBrush> _brushes = new(StringComparer.Ordinal);

    public bool Dark { get; }

    public Palette(string seedHex, bool dark)
    {
        Dark = dark;
        _colors = Build(seedHex, dark);
    }

    private static string H(double h, double s, double l) =>
        ColorUtil.HslToHex(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1));

    private static Color Parse(string hex)
    {
        var norm = ColorUtil.NormalizeHex(hex) ?? "#6750A4";
        return Color.FromRgb(
            Convert.ToByte(norm.Substring(1, 2), 16),
            Convert.ToByte(norm.Substring(3, 2), 16),
            Convert.ToByte(norm.Substring(5, 2), 16));
    }

    private static Dictionary<string, Color> Build(string seedHex, bool dark)
    {
        var (h, s0, _) = ColorUtil.HexToHsl(seedHex);
        var s = Math.Clamp(s0, 0.35, 0.9);
        var h2 = h + 60;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);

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
            map["Error"] = "#B3261E";
            map["ErrorContainer"] = "#F9DEDC";
            map["OnErrorContainer"] = "#410E0B";
            map["Background"] = H(h, Math.Min(s * 0.28, 0.22), 0.985);
            map["OnSurface"] = H(h, Math.Min(s * 0.35, 0.30), 0.11);
            map["OnSurfaceVariant"] = H(h, Math.Min(s * 0.28, 0.28), 0.31);
            map["Outline"] = H(h, Math.Min(s * 0.2, 0.2), 0.50);
            map["OutlineVariant"] = H(h, Math.Min(s * 0.25, 0.25), 0.80);
            map["SurfaceContainerLowest"] = "#FFFFFF";
            map["SurfaceContainerLow"] = H(h, Math.Min(s * 0.3, 0.28), 0.965);
            map["SurfaceContainer"] = H(h, Math.Min(s * 0.3, 0.28), 0.94);
            map["SurfaceContainerHigh"] = H(h, Math.Min(s * 0.3, 0.28), 0.915);
            map["SurfaceContainerHighest"] = H(h, Math.Min(s * 0.3, 0.28), 0.89);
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
            map["Error"] = "#F2B8B5";
            map["ErrorContainer"] = "#8C1D18";
            map["OnErrorContainer"] = "#F9DEDC";
            map["Background"] = H(h, Math.Min(s * 0.3, 0.25), 0.075);
            map["OnSurface"] = H(h, Math.Min(s * 0.2, 0.2), 0.92);
            map["OnSurfaceVariant"] = H(h, Math.Min(s * 0.2, 0.2), 0.78);
            map["Outline"] = H(h, Math.Min(s * 0.22, 0.22), 0.60);
            map["OutlineVariant"] = H(h, Math.Min(s * 0.25, 0.25), 0.32);
            map["SurfaceContainerLowest"] = H(h, Math.Min(s * 0.3, 0.25), 0.045);
            map["SurfaceContainerLow"] = H(h, Math.Min(s * 0.3, 0.25), 0.11);
            map["SurfaceContainer"] = H(h, Math.Min(s * 0.3, 0.25), 0.14);
            map["SurfaceContainerHigh"] = H(h, Math.Min(s * 0.3, 0.25), 0.17);
            map["SurfaceContainerHighest"] = H(h, Math.Min(s * 0.3, 0.25), 0.21);
            map["StatusGood"] = "#7ADB8F";
            map["StatusWarn"] = "#FFB86B";
            map["PingGoodBg"] = H(135, 0.35, 0.22);
            map["PingGoodFg"] = H(135, 0.55, 0.80);
            map["PingWarnBg"] = H(35, 0.45, 0.24);
            map["PingWarnFg"] = H(35, 0.9, 0.82);
            map["PingBadBg"] = "#8C1D18";
            map["PingBadFg"] = "#F9DEDC";
        }

        var result = new Dictionary<string, Color>(map.Count, StringComparer.Ordinal);
        foreach (var (key, hex) in map) result[key] = Parse(hex);
        return result;
    }

    public Color ColorOf(string key) => _colors.TryGetValue(key, out var c) ? c : Colors.Gray;

    public IBrush Brush(string key) => Brush(key, 255);

    public IBrush Brush(string key, byte alpha)
    {
        var cacheKey = alpha == 255 ? key : key + "@" + alpha;
        if (_brushes.TryGetValue(cacheKey, out var brush)) return brush;
        var c = ColorOf(key);
        if (alpha != 255) c = Color.FromArgb(alpha, c.R, c.G, c.B);
        brush = new ImmutableSolidColorBrush(c);
        _brushes[cacheKey] = brush;
        return brush;
    }
}
