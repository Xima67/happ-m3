using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HappM3.Core;

public static class Prefs
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HappM3");

    private static string ProfilesPath => Path.Combine(DataDir, "profiles.json");
    private static string SettingsPath => Path.Combine(DataDir, "settings.json");

    public static List<Profile> LoadProfiles()
    {
        try
        {
            if (!File.Exists(ProfilesPath)) return new List<Profile>();
            var json = File.ReadAllText(ProfilesPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<Profile>>(json, JsonOptions) ?? new List<Profile>();
        }
        catch
        {
            return new List<Profile>();
        }
    }

    public static void SaveProfiles(IReadOnlyList<Profile> profiles)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var json = JsonSerializer.Serialize(profiles, JsonOptions);
            File.WriteAllText(ProfilesPath, json, new UTF8Encoding(false));
        }
        catch
        {
        }
    }

    public static AppSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
            var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            return Sanitize(s);
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void SaveSettings(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsPath, json, new UTF8Encoding(false));
        }
        catch
        {
        }
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        s.ThemeMode = s.ThemeMode is "light" or "dark" or "system" ? s.ThemeMode : "system";
        s.Mtu = Math.Clamp(s.Mtu, 576, 9000);
        s.SeedColor = ColorUtil.NormalizeHex(s.SeedColor) ?? "#6750A4";
        s.ConnectionMode = s.ConnectionMode == "proxy" ? "proxy" : "tun";
        if (s.SubscriptionUrl != null && s.SubscriptionUrl.Trim().Length == 0) s.SubscriptionUrl = null;
        if (s.SelectedId != null && s.SelectedId.Length == 0) s.SelectedId = null;
        return s;
    }
}

public static class ColorUtil
{
    public static string? NormalizeHex(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var s = input.Trim();
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length == 8) s = s[2..];
        if (s.Length != 6) return null;
        foreach (var c in s)
        {
            if (!Uri.IsHexDigit(c)) return null;
        }
        return "#" + s.ToUpperInvariant();
    }

    public static (double H, double S, double L) HexToHsl(string hex)
    {
        var norm = NormalizeHex(hex) ?? "#6750A4";
        var r = int.Parse(norm.AsSpan(1, 2), NumberStyles.HexNumber) / 255.0;
        var g = int.Parse(norm.AsSpan(3, 2), NumberStyles.HexNumber) / 255.0;
        var b = int.Parse(norm.AsSpan(5, 2), NumberStyles.HexNumber) / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;
        var d = max - min;
        if (d < 1e-6) return (0, 0, l);
        var s = Math.Clamp(d / (1.0 - Math.Abs(2.0 * l - 1.0)), 0, 1);
        double h;
        if (Math.Abs(max - r) < 1e-9) h = 60.0 * (((g - b) / d) % 6.0);
        else if (Math.Abs(max - g) < 1e-9) h = 60.0 * (((b - r) / d) + 2.0);
        else h = 60.0 * (((r - g) / d) + 4.0);
        h = (h + 360.0) % 360.0;
        return (h, s, l);
    }

    public static string HslToHex(double h, double s, double l)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        var c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = l - c / 2.0;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        var ri = (int)Math.Round((r + m) * 255.0);
        var gi = (int)Math.Round((g + m) * 255.0);
        var bi = (int)Math.Round((b + m) * 255.0);
        return $"#{Math.Clamp(ri, 0, 255):X2}{Math.Clamp(gi, 0, 255):X2}{Math.Clamp(bi, 0, 255):X2}";
    }
}

public static class Format
{
    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} Б";
        string[] units = { "КБ", "МБ", "ГБ", "ТБ" };
        double value = bytes;
        var index = -1;
        while (value >= 1024.0 && index < units.Length - 1)
        {
            value /= 1024.0;
            index++;
        }
        return string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}", value, units[index]);
    }

    public static string FormatDuration(long ms)
    {
        var total = Math.Max(0, ms / 1000);
        var h = total / 3600;
        var m = (total % 3600) / 60;
        var s = total % 60;
        return $"{h:00}:{m:00}:{s:00}";
    }

    public const long PingPending = -2L;

    public static string FormatPing(long? ping) => ping switch
    {
        null => "Проверить пинг",
        PingPending => "Проверка…",
        < 0 => "Нет ответа",
        _ => $"{ping} мс"
    };
}
