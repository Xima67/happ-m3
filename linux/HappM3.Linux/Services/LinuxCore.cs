using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HappM3.Linux.Services;

public static class LinuxCore
{
    public static string ResolveCoreDir()
    {
        var candidates = new List<string>();
        var env = Environment.GetEnvironmentVariable("HAPP_M3_CORE_DIR");
        if (!string.IsNullOrWhiteSpace(env)) candidates.Add(env.Trim());
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "core"));
        candidates.Add("/usr/lib/happm3/core");
        candidates.Add("/opt/happm3/core");

        foreach (var dir in candidates)
        {
            var xray = Path.Combine(dir, "xray");
            if (File.Exists(xray))
            {
                EnsureExecutable(xray);
                return dir;
            }
        }

        throw new InvalidOperationException(
            "Не найдено ядро Xray (файл xray). Ожидаемые папки: " + string.Join(", ", candidates));
    }

    public static void EnsureExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            var mode = File.GetUnixFileMode(path);
            var wanted = mode | UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite
                         | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                         | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
            if (mode != wanted) File.SetUnixFileMode(path, wanted);
        }
        catch
        {
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEuid();

    public static bool IsRoot()
    {
        try
        {
            return OperatingSystem.IsLinux() && GetEuid() == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool HasTunPrivileges(string xrayPath)
    {
        if (IsRoot()) return true;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "getcap",
                Arguments = "\"" + xrayPath + "\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(psi);
            if (process == null) return false;
            var output = process.StandardOutput.ReadToEnd();
            try { process.WaitForExit(1500); } catch { }
            return output.Contains("cap_net_admin", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
