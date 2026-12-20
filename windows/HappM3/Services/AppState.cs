using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HappM3.Core;
using HappM3.Theme;

namespace HappM3.Services;

public enum VpnStatus
{
    Disconnected,
    Connecting,
    Connected,
    Disconnecting
}

public sealed class SeedSwatch : INotifyPropertyChanged
{
    public string Hex { get; }
    public string Name { get; }
    public Brush Brush { get; }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SeedSwatch(string hex, string name)
    {
        Hex = hex;
        Name = name;
        var brush = new SolidColorBrush(ThemeManager.ParseColor(hex));
        brush.Freeze();
        Brush = brush;
    }
}

public sealed class ProfileVm : INotifyPropertyChanged
{
    private static readonly Brush Fallback = Brushes.Gray;

    public Profile Profile { get; }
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
            Raise();
            Raise(nameof(PingText));
            Raise(nameof(PingBackground));
            Raise(nameof(PingForeground));
        }
    }

    public string PingText => Format.FormatPing(_ping);
    public Brush PingBackground => Resource(PingBgKey(_ping));
    public Brush PingForeground => Resource(PingFgKey(_ping));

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

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public void RefreshBrushes()
    {
        Raise(nameof(PingBackground));
        Raise(nameof(PingForeground));
    }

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

    private static Brush Resource(string key)
    {
        try
        {
            return Application.Current?.TryFindResource(key) as Brush ?? Fallback;
        }
        catch
        {
            return Fallback;
        }
    }
}

public sealed class AppState : INotifyPropertyChanged
{
    public const int ProxySocksPort = 10808;
    public const int ProxyHttpPort = 10809;
    public const string PingUrl = "https://www.gstatic.com/generate_204";
    public const string WindowsUpdateManifestUrl = "https://xima67.github.io/happ-m3/windows-update.json";

    private static readonly Version AppVersion = NormalizeVersion(typeof(AppState).Assembly.GetName().Version);
    private static readonly JsonSerializerOptions UpdateJsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly string[] PresetSeedColors =
    {
        "#6750A4", "#0B57D0", "#006A6A", "#146C2E", "#8B5000", "#B3261E", "#B53389", "#5C6BC0"
    };

    private static readonly string[] PresetSeedNames =
    {
        "Фиолетовый", "Синий", "Бирюзовый", "Зелёный", "Янтарный", "Красный", "Розовый", "Индиго"
    };

    public static AppState Current { get; } = new();

    private AppState()
    {
        for (var i = 0; i < PresetSeedColors.Length; i++)
            SeedSwatches.Add(new SeedSwatch(PresetSeedColors[i], PresetSeedNames[i]));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? Toast;
    public event Action<string>? NavigationRequested;

    public ObservableCollection<ProfileVm> Profiles { get; } = new();
    public List<SeedSwatch> SeedSwatches { get; } = new();
    public AppSettings Settings { get; private set; } = new();

    private XrayCore? _core;
    private XrayCore? _probe;
    private Task<string>? _coreReady;
    private bool _coreReadyDone;
    private string _coreVersion = "";
    private CancellationTokenSource? _pollCts;
    private SystemProxy.SavedProxy? _savedProxy;
    private readonly Stopwatch _sessionWatch = new();
    private DispatcherTimer? _timer;
    private long _totalUp;
    private long _totalDown;
    private VpnStatus _status = VpnStatus.Disconnected;
    private bool _isBusy;
    private bool _pingAllRunning;
    private string _errorText = "";
    private bool _initialized;
    private WindowsUpdateManifest? _availableUpdate;
    private string? _downloadedSetupPath;
    private bool _updateChecking;
    private bool _updateDownloading;
    private bool _updateReady;
    private bool _autoUpdateCheckStarted;
    private bool _autoSubscriptionRefreshStarted;
    private bool _subscriptionRefreshing;
    private string _updateStatusText = "Проверка обновлений ещё не выполнялась";
    private string _updateError = "";
    private double _updateProgress;
    private CancellationTokenSource? _updateCts;

    public VpnStatus Status => _status;
    public bool IsConnected => _status == VpnStatus.Connected;
    public bool IsTransitioning => _status is VpnStatus.Connecting or VpnStatus.Disconnecting;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            Raise();
        }
    }

    public bool HasError => _errorText.Length > 0;
    public string ErrorText => _errorText;

    public string StatusText => _status switch
    {
        VpnStatus.Connected => "Подключено",
        VpnStatus.Connecting => "Подключение…",
        VpnStatus.Disconnecting => "Отключение…",
        _ => "Не подключено"
    };

    public Brush StatusBrush => BrushOf(_status switch
    {
        VpnStatus.Connected => "StatusGood",
        VpnStatus.Connecting or VpnStatus.Disconnecting => "StatusWarn",
        _ => "Outline"
    });

    public string DurationText => _status switch
    {
        VpnStatus.Connected => Format.FormatDuration(_sessionWatch.ElapsedMilliseconds),
        VpnStatus.Connecting => "Подключение…",
        VpnStatus.Disconnecting => "Отключение…",
        _ => "Не подключено"
    };

    public string HintText => _status switch
    {
        VpnStatus.Connected => "Соединение защищено",
        VpnStatus.Connecting => "Запуск ядра Xray…",
        VpnStatus.Disconnecting => "Остановка ядра Xray…",
        _ => "Нажмите, чтобы подключиться"
    };

    public string PowerTooltip => _status switch
    {
        VpnStatus.Connected => "Отключиться",
        VpnStatus.Disconnected => "Подключиться",
        _ => "Подождите…"
    };

    public Brush PowerBackground => _status switch
    {
        VpnStatus.Connected => Gradient("Primary", "Tertiary"),
        VpnStatus.Connecting or VpnStatus.Disconnecting => Gradient("PrimaryContainer", "TertiaryContainer"),
        _ => Gradient("PrimaryContainer", "SurfaceContainerHighest")
    };

    public Brush PowerForeground => BrushOf(_status == VpnStatus.Connected ? "OnPrimary" : "OnPrimaryContainer");
    public Brush BrandBrush => Gradient("Primary", "Tertiary");
    public Brush PreviewBrush => Solid(Settings.SeedColor);

    private ProfileVm? SelectedProfile() =>
        Profiles.FirstOrDefault(p => p.IsSelected) ?? Profiles.FirstOrDefault(p => p.Profile.Id == Settings.SelectedId);

    public string SelectedName
    {
        get
        {
            var p = SelectedProfile();
            return p?.Name ?? "Сервер не выбран";
        }
    }

    public string SelectedDetail
    {
        get
        {
            var p = SelectedProfile();
            if (p == null) return IsEmpty ? "Добавьте сервер на вкладке «Серверы»" : "Выберите сервер на вкладке «Серверы»";
            return $"{p.Profile.Protocol.ToUpperInvariant()} · {p.Profile.Address}:{p.Profile.Port}";
        }
    }

    public bool HasSelection => SelectedProfile() != null;
    public string TrafficDownText => Format.FormatBytes(_totalDown);
    public string TrafficUpText => Format.FormatBytes(_totalUp);
    public bool IsEmpty => Profiles.Count == 0;
    public bool HasProfiles => Profiles.Count > 0;
    public string ProfilesCountText => Profiles.Count == 0 ? "Список пуст" : $"{Profiles.Count} {ServersWord(Profiles.Count)}";

    public string ModeHint
    {
        get
        {
            if (Settings.ConnectionMode == "proxy")
                return $"Режим: локальный прокси · SOCKS5 127.0.0.1:{ProxySocksPort} · HTTP 127.0.0.1:{ProxyHttpPort}";
            var admin = IsAdministrator() ? "" : " · требуются права администратора";
            return $"Режим: TUN (системный VPN) · MTU {Settings.Mtu}{admin}";
        }
    }

    public string CoreVersionText =>
        !_coreReadyDone ? "Ядро Xray: определяется…" : (_coreVersion.Length > 0 ? $"Ядро: {_coreVersion}" : "Ядро Xray: не найдено");

    public string AppVersionText => FormatVersion(AppVersion);
    public string UpdateStatusText => _updateStatusText;
    public string UpdateErrorText => _updateError;
    public bool HasUpdateError => _updateError.Length > 0;
    public bool IsUpdateChecking => _updateChecking;
    public bool IsUpdateDownloading => _updateDownloading;
    public bool CanCheckForUpdates => !_updateChecking && !_updateDownloading;
    public bool IsUpdateProgressVisible => _updateDownloading;
    public bool IsUpdateProgressIndeterminate => _updateDownloading && _updateProgress <= 0;
    public double UpdateProgress => _updateProgress;
    public bool UpdateReadyToInstall => _updateReady && _downloadedSetupPath != null;
    public bool HasAvailableUpdate => _availableUpdate != null && !_updateReady;
    public bool CanDownloadUpdate => _availableUpdate != null && !_updateDownloading && !_updateReady;
    public string UpdateVersionText => _availableUpdate == null ? "" : $"Доступно обновление {_availableUpdate.Version}";
    public string UpdateNotesText => _availableUpdate?.Notes ?? "";
    public bool AutoCheckUpdates => Settings.AutoCheckUpdates;
    public bool SortByPing => Settings.SortByPing;
    public string SortLabel => Settings.SortByPing ? "Сортировка: по пингу" : "Сортировка: по имени";

    public string ThemeMode => Settings.ThemeMode;
    public bool ThemeIsSystem => Settings.ThemeMode == "system";
    public bool ThemeIsLight => Settings.ThemeMode == "light";
    public bool ThemeIsDark => Settings.ThemeMode == "dark";
    public string SeedColor => Settings.SeedColor;

    public double CustomHue => ColorUtil.HexToHsl(Settings.SeedColor).H;
    public double CustomSatPct => Math.Clamp(ColorUtil.HexToHsl(Settings.SeedColor).S * 100.0, 20, 100);
    public double CustomLightPct => Math.Clamp(ColorUtil.HexToHsl(Settings.SeedColor).L * 100.0, 25, 75);
    public string CustomHueText => $"{Math.Round(CustomHue):0}°";
    public string CustomSatText => $"{Math.Round(CustomSatPct):0}%";
    public string CustomLightText => $"{Math.Round(CustomLightPct):0}%";

    public bool ModeIsTun => Settings.ConnectionMode != "proxy";
    public bool ModeIsProxy => Settings.ConnectionMode == "proxy";

    public string ModeDescription => Settings.ConnectionMode == "proxy"
        ? $"Xray поднимает локальные SOCKS5 (127.0.0.1:{ProxySocksPort}) и HTTP (127.0.0.1:{ProxyHttpPort}) прокси. Права администратора не нужны."
        : "Весь трафик компьютера идёт через виртуальный адаптер TUN. Требуются права администратора — приложение перезапустится с повышением прав.";

    public bool SetSystemProxy => Settings.SetSystemProxy;
    public int Mtu => Settings.Mtu;
    public string SubscriptionUrl => Settings.SubscriptionUrl ?? "";
    public bool HasSubscription => !string.IsNullOrWhiteSpace(Settings.SubscriptionUrl);
    public string LastImportError { get; private set; } = "";

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        Settings = Prefs.LoadSettings();
        Profiles.Clear();
        foreach (var p in Prefs.LoadProfiles())
        {
            if (string.IsNullOrEmpty(p.Id)) continue;
            Profiles.Add(new ProfileVm(p));
        }
        ApplyThemeCore();
        ApplyProfileSort();
        EnsureSelection(save: false);
        Prefs.SaveSettings(Settings);
        RaiseAll();
        _coreReady = Task.Run(PrepareCoreAsync);
    }

    private async Task<string> PrepareCoreAsync()
    {
        try
        {
            var dir = CoreAssets.EnsureExtracted(typeof(HappM3.App).Assembly);
            var core = new XrayCore(dir);
            core.UnexpectedExit += OnCoreUnexpectedExit;
            var probe = new XrayCore(dir);
            var version = await core.GetVersionAsync().ConfigureAwait(false);
            _core = core;
            _probe = probe;
            _coreVersion = version;
            _coreReadyDone = true;
            RunOnUi(() => Raise(nameof(CoreVersionText)));
            return dir;
        }
        catch (Exception ex)
        {
            _coreReadyDone = true;
            _coreVersion = "";
            RunOnUi(() =>
            {
                _errorText = "Не удалось распаковать ядро Xray: " + ex.Message;
                RaiseAll();
            });
            throw;
        }
    }

    public async Task ToggleAsync()
    {
        if (IsBusy) return;
        if (_status == VpnStatus.Connected)
        {
            await DisconnectAsync();
            return;
        }
        if (_status != VpnStatus.Disconnected) return;

        if (Settings.ConnectionMode == "tun" && !IsAdministrator())
        {
            if (!RelaunchElevated())
            {
                _errorText = "Для режима TUN нужны права администратора: подтвердите запрос UAC при перезапуске.";
                Toast?.Invoke("Не удалось получить права администратора");
                RaiseAll();
            }
            return;
        }
        await ConnectAsync();
    }

    public async Task ConnectAsync()
    {
        if (_status != VpnStatus.Disconnected || IsBusy) return;

        if (Settings.ConnectionMode == "tun" && !IsAdministrator())
        {
            _errorText = "Для режима TUN требуются права администратора.";
            RaiseAll();
            return;
        }

        var selected = SelectedProfile();
        if (selected == null)
        {
            _errorText = IsEmpty ? "Сначала добавьте сервер на вкладке «Серверы»." : "Сначала выберите сервер на вкладке «Серверы».";
            RaiseAll();
            Toast?.Invoke("Сервер не выбран");
            return;
        }

        _status = VpnStatus.Connecting;
        _errorText = "";
        IsBusy = true;
        RaiseAll();
        var proxyMode = Settings.ConnectionMode == "proxy";
        XrayCore? core = null;
        try
        {
            if (_coreReady != null) await _coreReady;
            core = _core ?? throw new InvalidOperationException("Ядро Xray недоступно");
            var proxyOutboundJson = selected.Profile.OutboundJson;
            if (string.IsNullOrWhiteSpace(proxyOutboundJson)) throw new InvalidOperationException("Некорректные данные сервера");
            var apiPort = XrayCore.GetFreePort();
            var config = proxyMode
                ? XrayConfig.BuildProxyConfig(proxyOutboundJson, apiPort, ProxySocksPort, ProxyHttpPort)
                : XrayConfig.BuildVpnConfig(proxyOutboundJson, Settings.Mtu, apiPort);
            await core.StartAsync(config, apiPort);

            if (proxyMode && Settings.SetSystemProxy)
            {
                _savedProxy = SystemProxy.Capture();
                if (!SystemProxy.Apply($"127.0.0.1:{ProxyHttpPort}", _savedProxy))
                    Toast?.Invoke("Не удалось включить системный прокси");
            }

            _totalUp = 0;
            _totalDown = 0;
            _sessionWatch.Restart();
            _status = VpnStatus.Connected;
            StartPolling(core);
            StartTimer();
            RaiseAll();
        }
        catch (Exception ex)
        {
            StopPolling();
            StopTimer();
            RestoreProxy();
            if (core != null)
            {
                try { await core.StopAsync(); } catch { }
            }
            _status = VpnStatus.Disconnected;
            _errorText = ex.Message;
            Toast?.Invoke("Не удалось подключиться");
            RaiseAll();
        }
        finally
        {
            IsBusy = false;
            RaiseAll();
        }
    }

    public async Task DisconnectAsync()
    {
        if (_status != VpnStatus.Connected) return;
        _status = VpnStatus.Disconnecting;
        IsBusy = true;
        RaiseAll();
        try
        {
            StopPolling();
            StopTimer();
            var core = _core;
            if (core != null) await core.StopAsync();
        }
        catch
        {
        }
        finally
        {
            RestoreProxy();
            _status = VpnStatus.Disconnected;
            IsBusy = false;
            RaiseAll();
        }
    }

    public async Task ShutdownAsync()
    {
        CancelUpdateDownload();
        StopPolling();
        var core = _core;
        if (core != null)
        {
            try { await core.StopAsync().ConfigureAwait(false); } catch { }
        }
        RestoreProxy();
        _status = VpnStatus.Disconnected;
    }

    public void StartAutoUpdateCheck()
    {
        if (_autoUpdateCheckStarted) return;
        _autoUpdateCheckStarted = true;
        if (Settings.AutoCheckUpdates) _ = CheckForUpdatesAsync(manual: false);
    }

    public void StartAutoRefreshSubscription()
    {
        if (_autoSubscriptionRefreshStarted) return;
        _autoSubscriptionRefreshStarted = true;
        if (HasSubscription) _ = RefreshSubscriptionAsync(silent: true);
    }

    public void SetAutoCheckUpdates(bool value)
    {
        if (Settings.AutoCheckUpdates == value) return;
        Settings.AutoCheckUpdates = value;
        Prefs.SaveSettings(Settings);
        Raise(nameof(AutoCheckUpdates));
        if (value) _ = CheckForUpdatesAsync(manual: false);
    }

    public async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateChecking || _updateDownloading) return;
        _updateChecking = true;
        _updateError = "";
        _updateStatusText = "Проверка обновлений…";
        RaiseUpdateState();
        var shouldDownload = false;
        try
        {
            using var http = CreateHttpClient(TimeSpan.FromSeconds(25));
            var json = await http.GetStringAsync(WindowsUpdateManifestUrl);
            var manifest = JsonSerializer.Deserialize<WindowsUpdateManifest>(json, UpdateJsonOptions)
                ?? throw new InvalidDataException("Пустой манифест обновлений.");
            var versionText = (manifest.Version ?? "").Trim().TrimStart('v', 'V');
            if (!Version.TryParse(versionText, out var remoteVersion))
                throw new InvalidDataException("Некорректная версия в манифесте обновлений.");
            remoteVersion = NormalizeVersion(remoteVersion);
            if (!IsAbsoluteHttpUrl(manifest.SetupUrl))
                throw new InvalidDataException("Некорректная ссылка на установщик.");
            if (!IsValidSha256(manifest.Sha256))
                throw new InvalidDataException("Некорректная контрольная сумма установщика.");

            if (remoteVersion <= AppVersion)
            {
                _availableUpdate = null;
                _downloadedSetupPath = null;
                _updateReady = false;
                _updateProgress = 0;
                _updateStatusText = $"Установлена последняя версия ({AppVersionText})";
                if (manual) Toast?.Invoke("У вас последняя версия Happ M3");
                return;
            }

            manifest.Version = versionText;
            _availableUpdate = manifest;
            _downloadedSetupPath = null;
            _updateReady = false;
            _updateProgress = 0;
            _updateStatusText = $"Доступно обновление {versionText}";
            shouldDownload = Settings.AutoCheckUpdates;
            if (manual) Toast?.Invoke($"Доступно обновление Happ M3 {versionText}");
        }
        catch (Exception ex)
        {
            _updateError = "Не удалось проверить обновления: " + ex.Message;
            _updateStatusText = "Не удалось проверить обновления";
            if (manual) Toast?.Invoke("Не удалось проверить обновления");
        }
        finally
        {
            _updateChecking = false;
            RaiseUpdateState();
        }

        if (shouldDownload && _availableUpdate != null)
            await DownloadUpdateAsync(manual: false);
    }

    public async Task DownloadUpdateAsync(bool manual = true)
    {
        if (_updateDownloading) return;
        var update = _availableUpdate;
        if (update == null)
        {
            if (manual) Toast?.Invoke("Обновление не найдено");
            return;
        }
        if (_updateReady && _downloadedSetupPath != null) return;

        _updateDownloading = true;
        _updateReady = false;
        _updateError = "";
        _updateProgress = 0;
        _updateStatusText = $"Загрузка обновления {update.Version}…";
        RaiseUpdateState();

        using var cts = new CancellationTokenSource();
        _updateCts = cts;
        var dir = UpdateDownloadDir;
        var path = Path.Combine(dir, $"HappM3-Setup-{SafeFileName(update.Version)}.exe");
        var temp = path + ".part";
        try
        {
            Directory.CreateDirectory(dir);
            if (File.Exists(path) && await Task.Run(() => VerifySha256(path, update.Sha256), cts.Token))
            {
                _downloadedSetupPath = path;
                _updateReady = true;
                _updateProgress = 1;
                _updateStatusText = $"Обновление {update.Version} готово к установке";
                if (manual) Toast?.Invoke($"Обновление Happ M3 {update.Version} готово");
                return;
            }
            if (File.Exists(path)) File.Delete(path);
            await Task.Run(() => DownloadAndVerifyAsync(update, path, temp, cts.Token), cts.Token);
            CleanupUpdateFiles(dir, path);
            _downloadedSetupPath = path;
            _updateReady = true;
            _updateProgress = 1;
            _updateStatusText = $"Обновление {update.Version} готово к установке";
            Toast?.Invoke($"Обновление Happ M3 {update.Version} готово к установке");
        }
        catch (OperationCanceledException)
        {
            _updateStatusText = "Загрузка обновления отменена";
        }
        catch (Exception ex)
        {
            _updateError = "Не удалось скачать обновление: " + ex.Message;
            _updateStatusText = "Не удалось скачать обновление";
            if (manual) Toast?.Invoke("Не удалось скачать обновление");
        }
        finally
        {
            TryDeleteFile(temp);
            _updateDownloading = false;
            _updateCts = null;
            RaiseUpdateState();
        }
    }

    public void CancelUpdateDownload()
    {
        try { _updateCts?.Cancel(); } catch { }
    }

    public async Task InstallUpdateAndRestartAsync()
    {
        var update = _availableUpdate;
        var setup = _downloadedSetupPath;
        if (update == null || setup == null || !File.Exists(setup))
        {
            _updateError = "Файл обновления не найден. Скачайте обновление ещё раз.";
            _updateStatusText = "Не удалось установить обновление";
            _updateReady = false;
            RaiseUpdateState();
            Toast?.Invoke("Файл обновления не найден");
            return;
        }

        _updateError = "";
        _updateStatusText = "Подготовка к установке…";
        RaiseUpdateState();

        bool valid;
        try { valid = await Task.Run(() => VerifySha256(setup, update.Sha256)); }
        catch { valid = false; }
        if (!valid)
        {
            _downloadedSetupPath = null;
            _updateReady = false;
            _updateError = "Файл обновления повреждён. Скачайте его ещё раз.";
            _updateStatusText = "Не удалось установить обновление";
            RaiseUpdateState();
            return;
        }

        var exePath = Environment.ProcessPath;
        var installDir = string.IsNullOrWhiteSpace(exePath) ? null : Path.GetDirectoryName(exePath);
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath) || installDir == null)
        {
            _updateError = "Не удалось определить папку установки приложения.";
            _updateStatusText = "Не удалось установить обновление";
            RaiseUpdateState();
            return;
        }

        try
        {
            Directory.CreateDirectory(Prefs.DataDir);
            var script = BuildUpdaterScript(setup, installDir, exePath);
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            if (Process.Start(psi) == null)
                throw new InvalidOperationException("Не удалось запустить программу обновления.");
            Application.Current?.Shutdown();
        }
        catch (Exception ex)
        {
            _updateError = "Не удалось запустить установку: " + ex.Message;
            _updateStatusText = "Не удалось установить обновление";
            RaiseUpdateState();
        }
    }

    private async Task DownloadAndVerifyAsync(WindowsUpdateManifest update, string path, string tempPath, CancellationToken ct)
    {
        using var http = CreateHttpClient(TimeSpan.FromMinutes(20));
        using var response = await http.GetAsync(update.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? (update.Size > 0 ? update.Size : 0);
        long received = 0;
        var lastPercent = -1;
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                received += read;
                if (total <= 0) continue;
                var percent = (int)Math.Clamp(received * 100.0 / total, 0, 100);
                if (percent == lastPercent) continue;
                lastPercent = percent;
                RunOnUi(() =>
                {
                    _updateProgress = percent / 100.0;
                    Raise(nameof(UpdateProgress));
                    Raise(nameof(IsUpdateProgressIndeterminate));
                });
            }
        }

        var actual = await ComputeSha256Async(tempPath, ct);
        if (!string.Equals(actual, update.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Контрольная сумма обновления не совпадает.");
        File.Move(tempPath, path, overwrite: true);
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
        var http = new HttpClient(handler) { Timeout = timeout };
        http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "HappM3-Windows/" + FormatVersion(AppVersion));
        return http;
    }

    private static bool VerifySha256(string path, string expected)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            var actual = Convert.ToHexString(sha.ComputeHash(stream));
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, ct);
        return Convert.ToHexString(hash);
    }

    private static string BuildUpdaterScript(string setupPath, string installDir, string exePath)
    {
        var logPath = Path.Combine(Prefs.DataDir, "update.log");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
        sb.AppendLine("$log = " + PsQuote(logPath));
        sb.AppendLine("function Write-Log([string]$message) { try { Add-Content -LiteralPath $log -Value ((Get-Date -Format o) + ' ' + $message) -Encoding UTF8 } catch {} }");
        sb.AppendLine("Write-Log 'Waiting for Happ M3 to exit'");
        sb.AppendLine("Wait-Process -Id " + Environment.ProcessId + " -ErrorAction SilentlyContinue");
        sb.AppendLine("Start-Sleep -Milliseconds 400");
        sb.AppendLine("Write-Log 'Running setup'");
        sb.AppendLine("$p = Start-Process -FilePath " + PsQuote(setupPath) + " -ArgumentList @('/S','/NOLAUNCH',('/DIR=\"' + " + PsQuote(installDir) + " + '\"')) -Wait -PassThru");
        sb.AppendLine("Write-Log ('Setup exit code: ' + $p.ExitCode)");
        sb.AppendLine("Start-Sleep -Milliseconds 300");
        sb.AppendLine("Write-Log 'Starting Happ M3'");
        sb.AppendLine("Start-Process -FilePath " + PsQuote(exePath) + " -WorkingDirectory " + PsQuote(installDir));
        return sb.ToString();
    }

    private static string PsQuote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string UpdateDownloadDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HappM3", "updates");

    private static void CleanupUpdateFiles(string dir, string keepPath)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "HappM3-Setup-*.exe"))
            {
                if (!string.Equals(file, keepPath, StringComparison.OrdinalIgnoreCase)) TryDeleteFile(file);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
        }
    }

    private static string SafeFileName(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
            sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
        var result = sb.ToString();
        return result.Length == 0 ? "update" : result;
    }

    private static bool IsAbsoluteHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static bool IsValidSha256(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static Version NormalizeVersion(Version? version)
    {
        if (version == null) return new Version(1, 0, 0);
        return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
    }

    private static string FormatVersion(Version version) =>
        $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

    public async Task<int> ImportTextAsync(string text)
    {
        var input = (text ?? "").Trim();
        LastImportError = "";
        if (input.Length == 0) return 0;
        List<Profile> parsed;
        if (IsHttpUrl(input))
        {
            if (IsBusy)
            {
                Toast?.Invoke("Дождитесь завершения текущей операции");
                return 0;
            }
            IsBusy = true;
            RaiseAll();
            try
            {
                var (content, error) = await FetchUrlAsync(input);
                if (error != null)
                {
                    LastImportError = error;
                    parsed = new List<Profile>();
                }
                else
                {
                    parsed = content == null ? new List<Profile>() : LinkParser.ParseLinks(content);
                }
            }
            finally
            {
                IsBusy = false;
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
            LastImportError = "";
            Toast?.Invoke($"Добавлено: {added} {ServersWord(added)}");
        }
        else if (LastImportError.Length == 0)
        {
            LastImportError = IsHttpUrl(input)
                ? "В подписке не найдено поддерживаемых серверов (vless, vmess, trojan, ss)."
                : "Не найдено ни одной корректной ссылки vless://, vmess://, trojan:// или ss://.";
        }
        return added;
    }

    public async Task<int> RefreshSubscriptionAsync(bool silent = false)
    {
        var url = Settings.SubscriptionUrl?.Trim();
        if (string.IsNullOrWhiteSpace(url))
        {
            if (!silent) Toast?.Invoke("Укажите ссылку на подписку в настройках");
            return 0;
        }
        if (!IsHttpUrl(url))
        {
            if (!silent) Toast?.Invoke("Ссылка на подписку должна начинаться с http:// или https://");
            return 0;
        }
        if (_subscriptionRefreshing || IsBusy || _status is VpnStatus.Connecting or VpnStatus.Disconnecting)
        {
            if (!silent) Toast?.Invoke("Дождитесь завершения текущей операции");
            return 0;
        }
        _subscriptionRefreshing = true;
        if (!silent)
        {
            IsBusy = true;
            RaiseAll();
        }
        try
        {
            var (content, error) = await FetchUrlAsync(url);
            if (error != null)
            {
                if (!silent)
                {
                    _errorText = error;
                    RaiseAll();
                    Toast?.Invoke(error);
                }
                return 0;
            }
            if (content == null)
            {
                if (!silent) Toast?.Invoke("Не удалось загрузить подписку");
                return 0;
            }
            var parsed = LinkParser.ParseLinks(content);
            if (parsed.Count == 0)
            {
                if (!silent)
                {
                    var message = "В подписке не найдено поддерживаемых серверов (поддерживаются vless, vmess, trojan, ss; формат Happ crypt5 — нет).";
                    _errorText = message;
                    RaiseAll();
                    Toast?.Invoke(message);
                }
                return 0;
            }
            var added = MergeProfiles(parsed);
            if (!silent)
                Toast?.Invoke(added > 0 ? $"Подписка обновлена: +{added} {ServersWord(added)}" : "Подписка загружена, новых серверов нет");
            return added;
        }
        finally
        {
            _subscriptionRefreshing = false;
            if (!silent)
            {
                IsBusy = false;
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
                try { await _coreReady; } catch { }
            }
            var probe = _probe;
            long result = -1;
            if (probe != null) result = await probe.MeasureDelayAsync(vm.Profile, PingUrl);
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
            Toast?.Invoke("Серверов пока нет");
            return;
        }
        _pingAllRunning = true;
        try
        {
            foreach (var vm in list) await PingProfileAsync(vm, applySort: false);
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
            Toast?.Invoke("Отключите VPN, чтобы сменить сервер");
            return;
        }
        if (vm.IsSelected) return;
        Settings.SelectedId = vm.Profile.Id;
        foreach (var p in Profiles) p.IsSelected = ReferenceEquals(p, vm);
        Prefs.SaveSettings(Settings);
        RaiseAll();
    }

    public void RemoveProfile(ProfileVm vm)
    {
        if (!Profiles.Contains(vm)) return;
        if (_status != VpnStatus.Disconnected && vm.IsSelected)
        {
            Toast?.Invoke("Нельзя удалить активный сервер");
            return;
        }
        var wasSelected = vm.IsSelected || vm.Profile.Id == Settings.SelectedId;
        Profiles.Remove(vm);
        if (wasSelected) Settings.SelectedId = Profiles.Count > 0 ? Profiles[0].Profile.Id : null;
        EnsureSelection();
        PersistProfiles();
        Prefs.SaveSettings(Settings);
        RaiseAll();
        Toast?.Invoke("Сервер удалён");
    }

    public void SetThemeMode(string mode)
    {
        if (mode is not ("system" or "light" or "dark")) return;
        if (Settings.ThemeMode == mode)
        {
            ApplyThemeCore();
            return;
        }
        Settings.ThemeMode = mode;
        Prefs.SaveSettings(Settings);
        ApplyThemeCore();
    }

    public void SetSeedColor(string hex)
    {
        var norm = ColorUtil.NormalizeHex(hex);
        if (norm == null) return;
        Settings.SeedColor = norm;
        Prefs.SaveSettings(Settings);
        ApplyThemeCore();
    }

    public void SetSeedFromHsl(double hue, double saturation, double lightness)
    {
        SetSeedColor(ColorUtil.HslToHex(hue, Math.Clamp(saturation, 0, 1), Math.Clamp(lightness, 0, 1)));
    }

    public void SetConnectionMode(string mode)
    {
        var norm = mode == "proxy" ? "proxy" : "tun";
        if (Settings.ConnectionMode == norm) return;
        Settings.ConnectionMode = norm;
        SaveSettings();
    }

    public void SetSetSystemProxy(bool value)
    {
        var changed = Settings.SetSystemProxy != value;
        Settings.SetSystemProxy = value;
        SaveSettings();
        if (!changed) return;
        if (_status == VpnStatus.Connected && Settings.ConnectionMode == "proxy")
        {
            if (value)
            {
                _savedProxy ??= SystemProxy.Capture();
                if (!SystemProxy.Apply($"127.0.0.1:{ProxyHttpPort}", _savedProxy))
                    Toast?.Invoke("Не удалось включить системный прокси");
            }
            else
            {
                RestoreProxy();
            }
        }
    }

    public void SetMtu(int mtu)
    {
        var clamped = Math.Clamp(mtu, 576, 9000);
        if (Settings.Mtu == clamped) return;
        Settings.Mtu = clamped;
        SaveSettings();
    }

    public void SetSubscriptionUrl(string? url)
    {
        var norm = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (Settings.SubscriptionUrl == norm) return;
        Settings.SubscriptionUrl = norm;
        SaveSettings();
    }

    public void SetSortByPing(bool value)
    {
        if (Settings.SortByPing == value)
        {
            ApplyProfileSort();
            return;
        }
        Settings.SortByPing = value;
        Prefs.SaveSettings(Settings);
        Raise(nameof(SortByPing));
        Raise(nameof(SortLabel));
        ApplyProfileSort();
    }

    public void RequestNavigation(string page) => NavigationRequested?.Invoke(page);

    public void ReportError(string message)
    {
        _errorText = message;
        Toast?.Invoke(message);
        RaiseAll();
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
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
            using var response = await http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                return (null, $"Сервер подписки ответил ошибкой {code} ({response.ReasonPhrase}). Ссылка могла устареть, быть отозвана или заблокирована — получите новую ссылку у провайдера.");
            }
            return (await response.Content.ReadAsStringAsync(), null);
        }
        catch (TaskCanceledException)
        {
            return (null, "Сервер подписки не отвечает (таймаут 20 секунд).");
        }
        catch (Exception ex)
        {
            return (null, "Не удалось связаться с сервером подписки: " + ex.Message);
        }
    }

    private int MergeProfiles(IEnumerable<Profile> incoming)
    {
        var existing = new Dictionary<string, ProfileVm>(StringComparer.Ordinal);
        foreach (var vm in Profiles)
            existing[vm.Profile.Id] = vm;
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
            var vm = new ProfileVm(profile);
            Profiles.Add(vm);
            existing[profile.Id] = vm;
            added++;
        }
        if (added > 0 || updated > 0)
        {
            PersistProfiles();
            EnsureSelection();
            Prefs.SaveSettings(Settings);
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
        var ordered = Settings.SortByPing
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

    private void PersistProfiles()
    {
        Prefs.SaveProfiles(Profiles.Select(p => p.Profile).ToList());
    }

    private void EnsureSelection(bool save = true)
    {
        var selected = Profiles.FirstOrDefault(p => p.Profile.Id == Settings.SelectedId);
        if (selected == null && Profiles.Count > 0)
        {
            selected = Profiles[0];
            Settings.SelectedId = selected.Profile.Id;
            if (save) Prefs.SaveSettings(Settings);
        }
        else if (Profiles.Count == 0)
        {
            Settings.SelectedId = null;
            if (save) Prefs.SaveSettings(Settings);
        }
        foreach (var p in Profiles) p.IsSelected = ReferenceEquals(p, selected);
    }

    private void SaveSettings()
    {
        Prefs.SaveSettings(Settings);
        RaiseAll();
    }

    private void ApplyThemeCore()
    {
        ThemeManager.Apply(Settings.ThemeMode, Settings.SeedColor);
        foreach (var sw in SeedSwatches)
            sw.IsSelected = string.Equals(sw.Hex, Settings.SeedColor, StringComparison.OrdinalIgnoreCase);
        foreach (var vm in Profiles) vm.RefreshBrushes();
        RaiseAll();
    }

    private void OnCoreUnexpectedExit(int code)
    {
        RunOnUi(() => HandleUnexpectedExit(code));
    }

    private void HandleUnexpectedExit(int code)
    {
        StopPolling();
        StopTimer();
        RestoreProxy();
        if (_status == VpnStatus.Disconnected) return;
        _status = VpnStatus.Disconnected;
        _isBusy = false;
        _errorText = $"Ядро Xray неожиданно завершилось (код {code}).";
        Toast?.Invoke("Соединение разорвано");
        RaiseAll();
    }

    private void RestoreProxy()
    {
        var saved = _savedProxy;
        _savedProxy = null;
        if (saved != null) SystemProxy.Restore(saved);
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
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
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

    private static bool RelaunchElevated()
    {
        try
        {
            var exe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (exe.Length == 0) return false;
            string arguments;
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var dll = Assembly.GetEntryAssembly()?.Location ?? "";
                if (dll.Length == 0) return false;
                arguments = $"\"{dll}\" --autoconnect";
            }
            else
            {
                arguments = "--autoconnect";
            }
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas"
            };
            var process = Process.Start(psi);
            if (process == null) return false;
            Application.Current?.Shutdown();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RunOnUi(Action action)
    {
        try
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                action();
                return;
            }
            if (dispatcher.CheckAccess()) action();
            else dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
        }
        catch
        {
        }
    }

    private static Color ColorOf(string key)
    {
        try
        {
            return (Application.Current?.TryFindResource(key) as SolidColorBrush)?.Color ?? Colors.Gray;
        }
        catch
        {
            return Colors.Gray;
        }
    }

    private static Brush BrushOf(string key)
    {
        try
        {
            return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
        }
        catch
        {
            return Brushes.Gray;
        }
    }

    private static Brush Gradient(string fromKey, string toKey)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(ColorOf(fromKey), 0));
        g.GradientStops.Add(new GradientStop(ColorOf(toKey), 1));
        g.Freeze();
        return g;
    }

    private static Brush Solid(string hex)
    {
        var b = new SolidColorBrush(ThemeManager.ParseColor(hex));
        b.Freeze();
        return b;
    }

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void RaiseUpdateState()
    {
        Raise(nameof(UpdateStatusText));
        Raise(nameof(UpdateErrorText));
        Raise(nameof(HasUpdateError));
        Raise(nameof(IsUpdateChecking));
        Raise(nameof(IsUpdateDownloading));
        Raise(nameof(CanCheckForUpdates));
        Raise(nameof(IsUpdateProgressVisible));
        Raise(nameof(IsUpdateProgressIndeterminate));
        Raise(nameof(UpdateProgress));
        Raise(nameof(UpdateReadyToInstall));
        Raise(nameof(HasAvailableUpdate));
        Raise(nameof(CanDownloadUpdate));
        Raise(nameof(UpdateVersionText));
        Raise(nameof(UpdateNotesText));
    }

    private void RaiseAll() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
