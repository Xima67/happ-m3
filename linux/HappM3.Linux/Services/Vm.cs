using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using HappM3.Core;

namespace HappM3.Linux.Services;

public sealed class SeedSwatch : INotifyPropertyChanged
{
    public string Hex { get; }
    public string Name { get; }
    public IBrush Brush { get; }
    public Func<string, IBrush>? BrushOf { get; set; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            Raise();
            Raise(nameof(OutlineBrush));
        }
    }

    public IBrush OutlineBrush => _isSelected ? BrushOf?.Invoke("OnSurface") ?? Brushes.Transparent : Brushes.Transparent;

    public event PropertyChangedEventHandler? PropertyChanged;

    public SeedSwatch(string hex, string name)
    {
        Hex = hex;
        Name = name;
        var norm = ColorUtil.NormalizeHex(hex) ?? "#6750A4";
        var color = Color.FromRgb(
            Convert.ToByte(norm.Substring(1, 2), 16),
            Convert.ToByte(norm.Substring(3, 2), 16),
            Convert.ToByte(norm.Substring(5, 2), 16));
        Brush = new ImmutableSolidColorBrush(color);
    }

    public void RefreshBrushes() => Raise(nameof(OutlineBrush));

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ProfileVm : INotifyPropertyChanged
{
    public Profile Profile { get; }
    public Func<string, IBrush>? BrushOf { get; set; }

    public string Name => Profile.Name;
    public string Subtitle => $"{Profile.Protocol.ToUpperInvariant()} · {Profile.Address}:{Profile.Port}";

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            Raise();
            Raise(nameof(RowBorderBrush));
        }
    }

    private bool _isPinging;
    public bool IsPinging
    {
        get => _isPinging;
        set
        {
            if (_isPinging == value) return;
            _isPinging = value;
            Raise();
        }
    }

    private long? _ping;
    public long? Ping
    {
        get => _ping;
        set
        {
            if (_ping == value) return;
            _ping = value;
            Raise(nameof(PingText));
            Raise(nameof(PingBackground));
            Raise(nameof(PingForeground));
        }
    }

    public string PingText => Format.FormatPing(_ping);
    public IBrush PingBackground => BrushOf?.Invoke(PingBgKey(_ping)) ?? Brushes.Gray;
    public IBrush PingForeground => BrushOf?.Invoke(PingFgKey(_ping)) ?? Brushes.White;
    public IBrush RowBorderBrush => IsSelected ? BrushOf?.Invoke("Primary") ?? Brushes.Transparent : Brushes.Transparent;
    public IBrush CardBackground => BrushOf?.Invoke("SurfaceContainerLow") ?? Brushes.Transparent;
    public IBrush NameBrush => BrushOf?.Invoke("OnSurface") ?? Brushes.White;
    public IBrush SubtitleBrush => BrushOf?.Invoke("OnSurfaceVariant") ?? Brushes.Gray;

    public ProfileVm(Profile profile)
    {
        Profile = profile;
    }

    public void Update(Profile profile)
    {
        Profile.Name = profile.Name;
        Profile.Protocol = profile.Protocol;
        Profile.Address = profile.Address;
        Profile.Port = profile.Port;
        Profile.OutboundJson = profile.OutboundJson;
        Profile.RawLink = profile.RawLink;
        Ping = null;
        Raise(nameof(Name));
        Raise(nameof(Subtitle));
    }

    public void RefreshBrushes()
    {
        Raise(nameof(PingBackground));
        Raise(nameof(PingForeground));
        Raise(nameof(RowBorderBrush));
        Raise(nameof(CardBackground));
        Raise(nameof(NameBrush));
        Raise(nameof(SubtitleBrush));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private static string PingBgKey(long? ping)
    {
        if (ping == null || ping == Format.PingPending) return "SurfaceContainerHighest";
        if (ping < 0) return "ErrorContainer";
        if (ping < 100) return "PingGoodBg";
        if (ping < 300) return "PingWarnBg";
        return "PingBadBg";
    }

    private static string PingFgKey(long? ping)
    {
        if (ping == null || ping == Format.PingPending) return "OnSurfaceVariant";
        if (ping < 0) return "OnErrorContainer";
        if (ping < 100) return "PingGoodFg";
        if (ping < 300) return "PingWarnFg";
        return "PingBadFg";
    }

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
