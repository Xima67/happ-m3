using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using HappM3.Core;

namespace HappM3.Linux.Services;

public enum VpnStatus
{
    Disconnected,
    Connecting,
    Connected,
    Disconnecting
}

public sealed class LinuxAppState : INotifyPropertyChanged
{
    public const int ProxySocksPort = 10808;
    public const int ProxyHttpPort = 10809;
    public const string PingUrl = "https://www.gstatic.com/generate_204";

    private static readonly string[] PresetSeedColors =
    {
        "#6750A4", "#0B57D0", "#006A6A", "#146C2E", "#8B5000", "#B3261E", "#B53389", "#5C6BC0"
    };

    private static readonly string[] PresetSeedNames =
    {
        "Фиолетовый", "Синий", "Бирюзовый", "Зелёный", "Янтарный", "Красный", "Розовый", "Индиго"
    };

    private static readonly Version AppVersion = NormalizeVersion(typeof(LinuxAppState).Assembly.GetName().Version);

    private readonly List<SeedSwatch> _seedSwatches = new();

    private AppSettings _settings = new();
    private Palette _palette = new("#6750A4", false);
    private bool _initialized;
    private VpnStatus _status = VpnStatus.Disconnected;
    private bool _isBusy;
    private string _errorText = "";
    private string _coreVersion = "";
    private string _coreDir = "";
    private bool _coreReadyDone;
    private bool _tunPrivilegesOk = true;
    private Task<string>? _coreReady;
    private XrayCore? _core;
    private XrayCore? _probe;
    private CancellationTokenSource? _pollCts;
    private DispatcherTimer? _timer;
    private readonly Stopwatch _sessionWatch = new();
    private long _totalUp;
    private long _totalDown;
    private bool _subscriptionRefreshing;
    private bool _pingAllRunning;
    private bool _autoRefreshStarted;
    private string _importError = "";
    private string _mtuText = "1500";
    private string _subscriptionUrlText = "";

    public LinuxAppState()
    {
        for (var i = 0; i < PresetSeedColors.Length; i++)
            _seedSwatches.Add(new SeedSwatch(PresetSeedColors[i], PresetSeedNames[i]));
    }

    public ObservableCollection<ProfileVm> Profiles { get; } = new();
    public IReadOnlyList<SeedSwatch> SeedSwatches => _seedSwatches;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? ToastRequested;

    public int ProxySocksPortValue => ProxySocksPort;
    public int ProxyHttpPortValue => ProxyHttpPort;

    private IBrush B(string key, byte alpha = 255) => _palette.Brush(key, alpha);

    public IBrush BackgroundBrush => B("Background");
    public IBrush SidebarBrush => B("SurfaceContainerLow", 214);
    public IBrush CardBrush => B("SurfaceContainerLow", 222);
    public IBrush CardHighBrush => B("SurfaceContainerHigh", 230);
    public IBrush InputBrush => B("SurfaceContainerHighest", 232);
    public IBrush OnSurfaceBrush => B("OnSurface");
    public IBrush OnSurfaceVariantBrush => B("OnSurfaceVariant");
    public IBrush OutlineBrush => B("Outline");
    public IBrush OutlineVariantBrush => B("OutlineVariant");
    public IBrush PrimaryBrush => B("Primary");
    public IBrush OnPrimaryBrush => B("OnPrimary");
    public IBrush PrimaryContainerBrush => B("PrimaryContainer");
    public IBrush OnPrimaryContainerBrush => B("OnPrimaryContainer");
    public IBrush SecondaryContainerBrush => B("SecondaryContainer");
    public IBrush OnSecondaryContainerBrush => B("OnSecondaryContainer");
    public IBrush ErrorBrush => B("Error");
    public IBrush ErrorContainerBrush => B("ErrorContainer");
    public IBrush OnErrorContainerBrush => B("OnErrorContainer");

    public IBrush StatusBrush => _status switch
    {
        VpnStatus.Connected => B("StatusGood"),
        VpnStatus.Connecting or VpnStatus.Disconnecting => B("StatusWarn"),
        _ => B("Outline")
    };

    public IBrush PowerBackgroundBrush => _status switch
    {
        VpnStatus.Connected => B("PrimaryContainer"),
        VpnStatus.Connecting or VpnStatus.Disconnecting => B("SurfaceContainerHighest"),
        _ => B("Primary")
    };

    public IBrush PowerForegroundBrush => _status switch
    {
        VpnStatus.Connected => B("OnPrimaryContainer"),
        VpnStatus.Connecting or VpnStatus.Disconnecting => B("OnSurface"),
        _ => B("OnPrimary")
    };

    public string StatusText => _status switch
    {
        VpnStatus.Connected => "Подключено",
        VpnStatus.Connecting => "Подключение…",
        VpnStatus.Disconnecting => "Отключение…",
        _ => "Не подключено"
    };

    public string PowerLabel => _status switch
    {
        VpnStatus.Connected => "Отключить",
        VpnStatus.Connecting => "Подключение…",
        VpnStatus.Disconnecting => "Отключение…",
        _ => "Подключить"
    };

    public bool IsConnected => _status == VpnStatus.Connected;
    public bool IsBusy => _isBusy;
    public bool CanToggle => !_isBusy && _status is VpnStatus.Disconnected or VpnStatus.Connected;
    public string ErrorText => _errorText;
    public bool HasError => _errorText.Length > 0;
    public string DurationText => _status == VpnStatus.Connected ? Format.FormatDuration(_sessionWatch.ElapsedMilliseconds) : "00:00:00";
    public string TrafficDownText => Format.FormatBytes(_totalDown);
    public string TrafficUpText => Format.FormatBytes(_totalUp);

    public string SelectedName => SelectedProfile()?.Name ?? "Сервер не выбран";
    public string SelectedDetail => SelectedProfile() is { } p ? p.Subtitle : "Добавьте сервер на вкладке «Серверы»";
    public bool IsEmpty => Profiles.Count == 0;
    public bool HasProfiles => Profiles.Count > 0;
    public string ProfilesCountText => $"{Profiles.Count} {ServersWord(Profiles.Count)}";

    public bool ModeIsTun
    {
        get => _settings.ConnectionMode != "proxy";
        set
        {
            if (value) SetConnectionMode("tun");
        }
    }

    public bool ModeIsProxy
    {
        get => _settings.ConnectionMode == "proxy";
        set
        {
            if (value) SetConnectionMode("proxy");
        }
    }

    public string ModeDescription => _settings.ConnectionMode == "proxy"
        ? $"Xray поднимает локальный SOCKS5 (127.0.0.1:{ProxySocksPort}) и HTTP (127.0.0.1:{ProxyHttpPort}) прокси. Укажите их в настройках приложений или браузера вручную — системный прокси приложение не меняет."
        : $"Весь трафик системы пойдёт через туннель TUN (MTU {_settings.Mtu}), включая DNS. Для работы режима ядру Xray нужны права CAP_NET_ADMIN и CAP_NET_RAW.";

    public string MtuText
    {
        get => _mtuText;
        set
        {
            if (_mtuText == value) return;
            _mtuText = value ?? "";
            Raise();
        }
    }

    public string SubscriptionUrlText
    {
        get => _subscriptionUrlText;
        set
        {
            var norm = value ?? "";
            if (_subscriptionUrlText == norm) return;
            _subscriptionUrlText = norm;
            Raise();
            SetSubscriptionUrl(norm);
        }
    }

    public bool SortByPing
    {
        get => _settings.SortByPing;
        set
        {
            if (_settings.SortByPing == value) return;
            _settings.SortByPing = value;
            Prefs.SaveSettings(_settings);
            Raise();
            ApplyProfileSort();
        }
    }

    public bool ThemeIsSystem
    {
        get => _settings.ThemeMode == "system";
        set
        {
            if (value) SetThemeMode("system");
        }
    }

    public bool ThemeIsLight
    {
        get => _settings.ThemeMode == "light";
        set
        {
            if (value) SetThemeMode("light");
        }
    }

    public bool ThemeIsDark
    {
        get => _settings.ThemeMode == "dark";
        set
        {
            if (value) SetThemeMode("dark");
        }
    }

    public string CoreVersionText => !_coreReadyDone
        ? "Проверка ядра Xray…"
        : (_coreVersion.Length > 0 ? $"Xray {_coreVersion}" : "Ядро Xray не найдено");

    public string AppVersionText => FormatVersion(AppVersion);
    public string CoreDirText => _coreDir.Length > 0 ? _coreDir : "—";
    public string DataDirText => Prefs.DataDir;
    public bool IsDark => _palette.Dark;

    public bool TunHintVisible => _coreReadyDone && !_tunPrivilegesOk && _settings.ConnectionMode != "proxy";

    public string TunHint => _coreDir.Length == 0
        ? "Для режима TUN ядру Xray нужны права CAP_NET_ADMIN и CAP_NET_RAW."
        : $"Для режима TUN ядру Xray нужны права CAP_NET_ADMIN и CAP_NET_RAW. Установите пакет Arch Linux (capabilities настраиваются автоматически) или выполните:\n  sudo setcap cap_net_admin,cap_net_raw+ep \"{Path.Combine(_coreDir, "xray")}\"\nЛибо переключитесь на режим «Локальный прокси».";

    public string LastImportError => _importError;
    public bool HasImportError => _importError.Length > 0;

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        _settings = Prefs.LoadSettings();
        _mtuText = _settings.Mtu.ToString();
        _subscriptionUrlText = _settings.SubscriptionUrl ?? "";
        Profiles.Clear();
        foreach (var p in Prefs.LoadProfiles())
        {
            if (string.IsNullOrEmpty(p.Id)) continue;
            Profiles.Add(new ProfileVm(p));
        }
        ApplyThemeCore();
        ApplyProfileSort();
        EnsureSelection(save: false);
        Prefs.SaveSettings(_settings);
        RaiseAll();
        _coreReady = Task.Run(PrepareCoreAsync);
    }

    private async Task<string> PrepareCoreAsync()
    {
        try
        {
            var dir = LinuxCore.ResolveCoreDir();
            var core = new XrayCore(dir);
            core.UnexpectedExit += OnCoreUnexpectedExit;
            var probe = new XrayCore(dir);
            var version = await core.GetVersionAsync().ConfigureAwait(false);
            _core = core;
            _probe = probe;
            _coreVersion = version;
            _coreDir = dir;
            _tunPrivilegesOk = LinuxCore.HasTunPrivileges(core.XrayPath);
            _coreReadyDone = true;
            RunOnUi(RaiseAll);
            return dir;
        }
        catch (Exception ex)
        {
            _coreReadyDone = true;
            _coreVersion = "";
            _tunPrivilegesOk = true;
            RunOnUi(() =>
            {
                _errorText = "Не удалось подготовить ядро Xray: " + ex.Message;
                RaiseAll();
            });
            throw;
        }
    }

    public async Task ToggleAsync()
    {
        if (_isBusy) return;
        if (_status == VpnStatus.Connected)
        {
            await DisconnectAsync();
            return;
        }
        if (_status != VpnStatus.Disconnected) return;
        await ConnectAsync();
    }

    public async Task ConnectAsync()
    {
        if (_status != VpnStatus.Disconnected || _isBusy) return;
        var selected = SelectedProfile();
        if (selected == null)
        {
            _errorText = IsEmpty
                ? "Добавьте хотя бы один сервер на вкладке «Серверы»."
                : "Выберите сервер на вкладке «Серверы».";
            RaiseAll();
            Toast("Сервер не выбран");
            return;
        }

        _status = VpnStatus.Connecting;
        _errorText = "";
        _isBusy = true;
        RaiseAll();
        var proxyMode = _settings.ConnectionMode == "proxy";
        XrayCore? core = null;
        try
        {
            if (_coreReady != null) await _coreReady.ConfigureAwait(true);
            core = _core ?? throw new InvalidOperationException("Ядро Xray недоступно");
            var outbound = selected.Profile.OutboundJson;
            if (string.IsNullOrWhiteSpace(outbound)) throw new InvalidOperationException("Повреждённые данные сервера");
            var apiPort = XrayCore.GetFreePort();
            var config = proxyMode
                ? XrayConfig.BuildProxyConfig(outbound, apiPort, ProxySocksPort, ProxyHttpPort)
                : XrayConfig.BuildVpnConfig(outbound, _settings.Mtu, apiPort, XrayConfig.DefaultTunName, linux: true);
            await core.StartAsync(config, apiPort).ConfigureAwait(true);

            _totalUp = 0;
            _totalDown = 0;
            _sessionWatch.Restart();
            _status = VpnStatus.Connected;
            StartPolling(core);
            StartTimer();
            Toast(proxyMode
                ? $"Прокси запущен: SOCKS5 127.0.0.1:{ProxySocksPort}, HTTP 127.0.0.1:{ProxyHttpPort}"
                : "VPN подключён (TUN)");
            RaiseAll();
        }
        catch (Exception ex)
        {
            StopPolling();
            StopTimer();
            if (core != null)
            {
                try { await core.StopAsync().ConfigureAwait(true); } catch { }
            }
            _status = VpnStatus.Disconnected;
            var message = ex.Message;
            if (!proxyMode && !_tunPrivilegesOk && LooksLikePermissionError(message))
                message += "\n" + TunHint;
            _errorText = message;
            Toast("Не удалось подключиться");
            RaiseAll();
        }
        finally
        {
            _isBusy = false;
            RaiseAll();
        }
    }

    private static bool LooksLikePermissionError(string message) =>
        message.Contains("permit", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("denied", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("operation", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("root", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("capabilit", StringComparison.OrdinalIgnoreCase);

    public async Task DisconnectAsync()
    {
        if (_status != VpnStatus.Connected) return;
        _status = VpnStatus.Disconnecting;
        _isBusy = true;
        RaiseAll();
        try
        {
            StopPolling();
            StopTimer();
            var core = _core;
            if (core != null) await core.StopAsync().ConfigureAwait(true);
        }
        catch
        {
        }
        finally
        {
            _status = VpnStatus.Disconnected;
            _isBusy = false;
            _errorText = "";
            RaiseAll();
        }
    }

    public async Task ShutdownAsync()
    {
        StopPolling();
        StopTimer();
        var core = _core;
        if (core != null)
        {
            try { await core.StopAsync().ConfigureAwait(false); } catch { }
        }
        _status = VpnStatus.Disconnected;
    }

    public void StartAutoRefreshSubscription()
    {
        if (_autoRefreshStarted) return;
        _autoRefreshStarted = true;
        if (!string.IsNullOrWhiteSpace(_settings.SubscriptionUrl))
            _ = RefreshSubscriptionAsync(silent: true);
    }

    public async Task<int> ImportTextAsync(string text)
    {
        var input = (text ?? "").Trim();
        LastImportErrorSet("");
        if (input.Length == 0) return 0;
        List<Profile> parsed;
        if (IsHttpUrl(input))
        {
            if (_isBusy)
            {
                LastImportErrorSet("Дождитесь завершения текущей операции");
                return 0;
            }
            _isBusy = true;
            RaiseAll();
            try
            {
                var (content, error) = await FetchUrlAsync(input).ConfigureAwait(true);
                if (error != null)
                {
                    LastImportErrorSet(error);
                    parsed = new List<Profile>();
                }
                else
                {
                    parsed = content == null ? new List<Profile>() : LinkParser.ParseLinks(content);
                }
            }
            finally
            {
                _isBusy = false;
                RaiseAll();
            }
        }
        else
        {
            parsed = LinkParser.ParseLinks(input);
        }

        var added = MergeProfiles(parsed);
        if (added > 0)
        {
            LastImportErrorSet("");
            Toast($"Добавлено: {added} {ServersWord(added)}");
        }
        else if (_importError.Length == 0)
        {
            LastImportErrorSet(IsHttpUrl(input)
                ? "В подписке не найдено серверов. Ожидаются ссылки vless, vmess, trojan или ss."
                : "Не удалось найти ссылки vless://, vmess://, trojan:// или ss://.");
        }
        return added;
    }

    private void LastImportErrorSet(string message)
    {
        _importError = message;
        Raise(nameof(LastImportError));
        Raise(nameof(HasImportError));
    }

    public async Task<int> RefreshSubscriptionAsync(bool silent = false)
    {
        var url = _settings.SubscriptionUrl?.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            if (!silent) Toast("Укажите ссылку на подписку в поле выше");
            return 0;
        }
        if (!IsHttpUrl(url))
        {
            if (!silent) Toast("Ссылка на подписку должна начинаться с http:// или https://");
            return 0;
        }
        if (_subscriptionRefreshing || _isBusy || _status is VpnStatus.Connecting or VpnStatus.Disconnecting)
        {
            if (!silent) Toast("Дождитесь завершения текущей операции");
            return 0;
        }

        _subscriptionRefreshing = true;
        if (!silent)
        {
            _isBusy = true;
            RaiseAll();
        }
        try
        {
            var (content, error) = await FetchUrlAsync(url).ConfigureAwait(true);
            if (error != null)
            {
                if (!silent)
                {
                    _errorText = error;
                    RaiseAll();
                    Toast(error);
                }
                return 0;
            }
            if (content == null)
            {
                if (!silent) Toast("Не удалось обновить подписку");
                return 0;
            }
            var parsed = LinkParser.ParseLinks(content);
            if (parsed.Count == 0)
            {
                if (!silent)
                {
                    var message = "В подписке не найдено серверов. Поддерживаются vless, vmess, trojan, ss; формат Happ crypt5 — нет.";
                    _errorText = message;
                    RaiseAll();
                    Toast(message);
                }
                return 0;
            }
            var added = MergeProfiles(parsed);
            if (!silent)
                Toast(added > 0
                    ? $"Подписка обновлена: +{added} {ServersWord(added)}"
                    : "Подписка загружена, новых серверов нет");
            return added;
        }
        finally
        {
            _subscriptionRefreshing = false;
            if (!silent)
            {
                _isBusy = false;
                RaiseAll();
            }
        }
    }

    public async Task PingProfileAsync(ProfileVm vm, bool applySort = true)
    {
        if (vm.IsPinging || !Profiles.Contains(vm)) return;
        vm.IsPinging = true;
        vm.Ping = Format.PingPending;
        try
        {
            if (_coreReady != null)
            {
                try { await _coreReady.ConfigureAwait(true); } catch { }
            }
            var probe = _probe;
            long result = -1;
            if (probe != null && _coreDir.Length > 0)
                result = await probe.MeasureDelayAsync(vm.Profile, PingUrl).ConfigureAwait(true);
            vm.Ping = result < 0 ? -1 : result;
        }
        catch
        {
            vm.Ping = -1;
        }
        finally
        {
            vm.IsPinging = false;
            if (applySort) ApplyProfileSort();
        }
    }

    public async Task PingAllAsync()
    {
        if (_pingAllRunning) return;
        var list = Profiles.ToList();
        if (list.Count == 0)
        {
            Toast("Серверов нет");
            return;
        }
        _pingAllRunning = true;
        try
        {
            foreach (var vm in list) await PingProfileAsync(vm, applySort: false).ConfigureAwait(true);
        }
        finally
        {
            _pingAllRunning = false;
            ApplyProfileSort();
        }
    }

    public void SelectProfile(ProfileVm vm)
    {
        if (!Profiles.Contains(vm)) return;
        if (_status != VpnStatus.Disconnected)
        {
            Toast("Отключите VPN, чтобы сменить сервер");
            return;
        }
        if (vm.IsSelected) return;
        _settings.SelectedId = vm.Profile.Id;
        foreach (var p in Profiles) p.IsSelected = ReferenceEquals(p, vm);
        Prefs.SaveSettings(_settings);
        RaiseAll();
    }

    public void RemoveProfile(ProfileVm vm)
    {
        if (!Profiles.Contains(vm)) return;
        if (_status != VpnStatus.Disconnected && vm.IsSelected)
        {
            Toast("Нельзя удалить выбранный сервер при активном подключении");
            return;
        }
        var wasSelected = vm.IsSelected || vm.Profile.Id == _settings.SelectedId;
        Profiles.Remove(vm);
        if (wasSelected) _settings.SelectedId = Profiles.Count > 0 ? Profiles[0].Profile.Id : null;
        EnsureSelection();
        PersistProfiles();
        Prefs.SaveSettings(_settings);
        RaiseAll();
        Toast("Сервер удалён");
    }

    public void SetThemeMode(string mode)
    {
        if (mode is not ("system" or "light" or "dark")) return;
        if (_settings.ThemeMode == mode)
        {
            ApplyThemeCore();
            return;
        }
        _settings.ThemeMode = mode;
        Prefs.SaveSettings(_settings);
        ApplyThemeCore();
    }

    public void SetSeedColor(string hex)
    {
        var norm = ColorUtil.NormalizeHex(hex);
        if (norm == null) return;
        _settings.SeedColor = norm;
        Prefs.SaveSettings(_settings);
        ApplyThemeCore();
    }

    public void SetConnectionMode(string mode)
    {
        var norm = mode == "proxy" ? "proxy" : "tun";
        if (_settings.ConnectionMode == norm) return;
        _settings.ConnectionMode = norm;
        Prefs.SaveSettings(_settings);
        RaiseAll();
    }

    public void ApplyMtu()
    {
        if (!int.TryParse((_mtuText ?? "").Trim(), out var value))
        {
            Toast("MTU должен быть числом от 576 до 9000");
            return;
        }
        var clamped = Math.Clamp(value, 576, 9000);
        _mtuText = clamped.ToString();
        if (_settings.Mtu == clamped)
        {
            Raise(nameof(MtuText));
            return;
        }
        _settings.Mtu = clamped;
        Prefs.SaveSettings(_settings);
        RaiseAll();
        Toast($"MTU: {clamped}. Применится при следующем подключении в режиме TUN.");
    }

    public void SetSubscriptionUrl(string? url)
    {
        var norm = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (_settings.SubscriptionUrl == norm) return;
        _settings.SubscriptionUrl = norm;
        Prefs.SaveSettings(_settings);
    }

    private void ApplyThemeCore()
    {
        var dark = ResolveDark(_settings.ThemeMode);
        _palette = new Palette(_settings.SeedColor, dark);
        try
        {
            if (Avalonia.Application.Current != null)
                Avalonia.Application.Current.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
        catch
        {
        }
        foreach (var sw in _seedSwatches)
        {
            sw.BrushOf = k => _palette.Brush(k);
            sw.IsSelected = string.Equals(sw.Hex, _settings.SeedColor, StringComparison.OrdinalIgnoreCase);
            sw.RefreshBrushes();
        }
        foreach (var vm in Profiles)
        {
            vm.BrushOf = k => _palette.Brush(k);
            vm.RefreshBrushes();
        }
        RaiseAll();
    }

    private static bool ResolveDark(string mode) => mode switch
    {
        "dark" => true,
        "light" => false,
        _ => DetectSystemDark()
    };

    private static bool DetectSystemDark()
    {
        try
        {
            var gtkTheme = Environment.GetEnvironmentVariable("GTK_THEME") ?? "";
            if (gtkTheme.Length > 0) return gtkTheme.Contains("dark", StringComparison.OrdinalIgnoreCase);
            var psi = new ProcessStartInfo
            {
                FileName = "gsettings",
                Arguments = "get org.gnome.desktop.interface color-scheme",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var process = Process.Start(psi);
            if (process != null)
            {
                var output = process.StandardOutput.ReadToEnd();
                try { process.WaitForExit(1500); } catch { }
                if (output.Contains("dark", StringComparison.OrdinalIgnoreCase)) return true;
                if (output.Contains("light", StringComparison.OrdinalIgnoreCase)) return false;
            }
        }
        catch
        {
        }
        return false;
    }

    private ProfileVm? SelectedProfile() =>
        Profiles.FirstOrDefault(p => p.Profile.Id == _settings.SelectedId) ?? Profiles.FirstOrDefault();

    private int MergeProfiles(IEnumerable<Profile> incoming)
    {
        var existing = new Dictionary<string, ProfileVm>(StringComparer.Ordinal);
        foreach (var vm in Profiles) existing[vm.Profile.Id] = vm;
        var added = 0;
        var updated = 0;
        foreach (var profile in incoming)
        {
            if (string.IsNullOrEmpty(profile.Id)) continue;
            if (existing.TryGetValue(profile.Id, out var current))
            {
                if (SameProfile(current.Profile, profile)) continue;
                current.Update(profile);
                updated++;
                continue;
            }
            var vm = new ProfileVm(profile) { BrushOf = k => _palette.Brush(k) };
            Profiles.Add(vm);
            existing[profile.Id] = vm;
            added++;
        }
        if (added > 0 || updated > 0)
        {
            PersistProfiles();
            EnsureSelection();
            Prefs.SaveSettings(_settings);
            ApplyProfileSort();
            RaiseAll();
        }
        return added;
    }

    private static bool SameProfile(Profile a, Profile b) =>
        a.Name == b.Name &&
        a.Protocol == b.Protocol &&
        a.Address == b.Address &&
        a.Port == b.Port &&
        a.OutboundJson == b.OutboundJson &&
        a.RawLink == b.RawLink;

    private void ApplyProfileSort()
    {
        if (Profiles.Count < 2) return;
        var ordered = _settings.SortByPing
            ? Profiles
                .OrderBy(p => PingRank(p.Ping))
                .ThenBy(p => p.Ping is >= 0 ? p.Ping!.Value : long.MaxValue)
                .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.Profile.Id, StringComparer.Ordinal)
                .ToList()
            : Profiles
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.Profile.Id, StringComparer.Ordinal)
                .ToList();
        for (var target = 0; target < ordered.Count; target++)
        {
            var currentIndex = Profiles.IndexOf(ordered[target]);
            if (currentIndex != target) Profiles.Move(currentIndex, target);
        }
    }

    private static int PingRank(long? ping) => ping switch
    {
        null => 2,
        Format.PingPending => 1,
        < 0 => 4,
        _ => 0
    };

    private void PersistProfiles() => Prefs.SaveProfiles(Profiles.Select(p => p.Profile).ToList());

    private void EnsureSelection(bool save = true)
    {
        var selected = Profiles.FirstOrDefault(p => p.Profile.Id == _settings.SelectedId);
        if (selected == null && Profiles.Count > 0)
        {
            selected = Profiles[0];
            _settings.SelectedId = selected.Profile.Id;
            if (save) Prefs.SaveSettings(_settings);
        }
        else if (Profiles.Count == 0)
        {
            _settings.SelectedId = null;
            if (save) Prefs.SaveSettings(_settings);
        }
        foreach (var p in Profiles) p.IsSelected = ReferenceEquals(p, selected);
    }

    private static bool IsHttpUrl(string s) =>
        !s.Contains('\n') && !s.Contains('\r') && !s.Contains(' ') &&
        (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
         s.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    private static async Task<(string? Content, string? Error)> FetchUrlAsync(string url)
    {
        try
        {
            using var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "HappM3/1.0");
            using var response = await http.GetAsync(url).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                return (null, $"Сервер подписки ответил ошибкой {code} ({response.ReasonPhrase}). Проверьте ссылку или попробуйте позже.");
            }
            return (await response.Content.ReadAsStringAsync().ConfigureAwait(false), null);
        }
        catch (TaskCanceledException)
        {
            return (null, "Сервер подписки не ответил (таймаут 20 секунд).");
        }
        catch (Exception ex)
        {
            return (null, "Не удалось загрузить подписку: " + ex.Message);
        }
    }

    public static string ServersWord(int count)
    {
        var n = Math.Abs(count);
        var mod100 = n % 100;
        var mod10 = n % 10;
        if (mod100 is >= 11 and <= 14) return "серверов";
        return mod10 switch
        {
            1 => "сервер",
            2 or 3 or 4 => "сервера",
            _ => "серверов"
        };
    }

    private static Version NormalizeVersion(Version? version)
    {
        if (version == null) return new Version(1, 0, 0);
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
    }

    private static string FormatVersion(Version version) =>
        $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

    private void OnCoreUnexpectedExit(int code) => RunOnUi(() => HandleUnexpectedExit(code));

    private void HandleUnexpectedExit(int code)
    {
        StopPolling();
        StopTimer();
        if (_status == VpnStatus.Disconnected) return;
        _status = VpnStatus.Disconnected;
        _isBusy = false;
        _errorText = $"Ядро Xray неожиданно завершилось (код {code}).";
        Toast("Соединение разорвано");
        RaiseAll();
    }

    private void StartPolling(XrayCore core)
    {
        StopPolling();
        var cts = new CancellationTokenSource();
        _pollCts = cts;
        var ct = cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                try
                {
                    var (up, down) = await core.QueryTrafficAsync(ct).ConfigureAwait(false);
                    if (ct.IsCancellationRequested) break;
                    RunOnUi(() =>
                    {
                        if (ct.IsCancellationRequested) return;
                        _totalUp += up;
                        _totalDown += down;
                        Raise(nameof(TrafficUpText));
                        Raise(nameof(TrafficDownText));
                    });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                }
            }
        });
    }

    private void StopPolling()
    {
        var cts = _pollCts;
        _pollCts = null;
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
    }

    private void StartTimer()
    {
        StopTimer();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += Timer_Tick;
        _timer = timer;
        timer.Start();
    }

    private void StopTimer()
    {
        var timer = _timer;
        _timer = null;
        if (timer == null) return;
        timer.Stop();
        timer.Tick -= Timer_Tick;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_status == VpnStatus.Connected) Raise(nameof(DurationText));
    }

    private void Toast(string message) => ToastRequested?.Invoke(message);

    private static void RunOnUi(Action action)
    {
        try
        {
            if (Dispatcher.UIThread.CheckAccess()) action();
            else Dispatcher.UIThread.Post(action);
        }
        catch
        {
        }
    }

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void RaiseAll() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
