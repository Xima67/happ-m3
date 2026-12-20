namespace HappM3.Core;

public sealed class Profile
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Protocol { get; set; } = "";
    public string Address { get; set; } = "";
    public int Port { get; set; }
    public string OutboundJson { get; set; } = "";
    public string RawLink { get; set; } = "";
}

public sealed class AppSettings
{
    public string ThemeMode { get; set; } = "system";
    public string SeedColor { get; set; } = "#6750A4";
    public int Mtu { get; set; } = 1500;
    public string? SelectedId { get; set; }
    public string? SubscriptionUrl { get; set; }
    public string ConnectionMode { get; set; } = "tun";
    public bool SetSystemProxy { get; set; } = true;
    public bool SortByPing { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
}
