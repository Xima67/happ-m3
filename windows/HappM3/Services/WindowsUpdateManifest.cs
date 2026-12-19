namespace HappM3.Services;

public sealed class WindowsUpdateManifest
{
    public string Version { get; set; } = "";
    public string SetupUrl { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
    public string? ReleaseUrl { get; set; }
    public string? Notes { get; set; }
}
