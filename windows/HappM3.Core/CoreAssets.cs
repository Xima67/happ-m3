using System.Reflection;

namespace HappM3.Core;

public static class CoreAssets
{
    private static readonly string[] AssetNames = { "xray.exe", "wintun.dll", "geoip.dat", "geosite.dat" };

    public static string AppDataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HappM3");

    public static string CoreDir => Path.Combine(AppDataDir, "core");

    public static string RunDir => Path.Combine(AppDataDir, "run");

    public static string EnsureExtracted(Assembly resourceAssembly)
    {
        var dir = CoreDir;
        Directory.CreateDirectory(dir);
        foreach (var name in AssetNames)
        {
            using var stream = resourceAssembly.GetManifestResourceStream("assets/" + name)
                               ?? throw new InvalidOperationException("Встроенный ресурс не найден: " + name);
            var dest = Path.Combine(dir, name);
            var info = new FileInfo(dest);
            if (info.Exists && info.Length == stream.Length) continue;
            var tmp = dest + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.CopyTo(fs);
            }
            File.Move(tmp, dest, overwrite: true);
        }
        return dir;
    }
}
