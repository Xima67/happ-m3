using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HappM3.Core;

public static class SystemProxy
{
    private const string SettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const int InternetOptionRefresh = 37;
    private const int InternetOptionSettingsChanged = 39;

    public sealed record SavedProxy(bool Enable, string? Server, string? Override);

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    public static SavedProxy Capture()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: false);
            if (key == null) return new SavedProxy(false, null, null);
            var enable = key.GetValue("ProxyEnable") is int v && v != 0;
            var server = key.GetValue("ProxyServer") as string;
            var ovr = key.GetValue("ProxyOverride") as string;
            return new SavedProxy(enable, server, ovr);
        }
        catch
        {
            return new SavedProxy(false, null, null);
        }
    }

    public static bool Apply(string hostPort, SavedProxy saved)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
            if (key == null) return false;
            key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
            key.SetValue("ProxyServer", hostPort, RegistryValueKind.String);
            var ovr = string.IsNullOrEmpty(saved.Override) ? "<local>" : saved.Override;
            key.SetValue("ProxyOverride", ovr, RegistryValueKind.String);
            Notify();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void Restore(SavedProxy? saved)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
            if (key == null) return;
            var enable = saved?.Enable ?? false;
            key.SetValue("ProxyEnable", enable ? 1 : 0, RegistryValueKind.DWord);
            if (saved?.Server != null) key.SetValue("ProxyServer", saved.Server, RegistryValueKind.String);
            else key.DeleteValue("ProxyServer", throwOnMissingValue: false);
            if (saved?.Override != null) key.SetValue("ProxyOverride", saved.Override, RegistryValueKind.String);
            else key.DeleteValue("ProxyOverride", throwOnMissingValue: false);
            Notify();
        }
        catch
        {
        }
    }

    private static void Notify()
    {
        try
        {
            InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
            InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
        }
        catch
        {
        }
    }
}
