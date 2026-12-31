using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace HappM3.Core;

public sealed class XrayCore
{
    private readonly string _coreDir;
    private Process? _process;
    private StatsClient? _stats;
    private int _apiPort;
    private volatile bool _stopping;
    private readonly object _logLock = new();
    private readonly StringBuilder _log = new();

    public XrayCore(string coreDir)
    {
        _coreDir = coreDir;
    }

    public event Action<int>? UnexpectedExit;

    public string XrayPath => Path.Combine(_coreDir, OperatingSystem.IsWindows() ? "xray.exe" : "xray");

    public bool IsRunning => _process is { HasExited: false };

    public string LogSnapshot()
    {
        lock (_logLock) return _log.ToString();
    }

    private void ClearLog()
    {
        lock (_logLock) _log.Clear();
    }

    private void AppendLog(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (_logLock)
        {
            _log.AppendLine(line.Trim());
            if (_log.Length > 4000) _log.Remove(0, _log.Length - 4000);
        }
    }

    private ProcessStartInfo MakePsi(string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = XrayPath,
            Arguments = arguments,
            WorkingDirectory = _coreDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["XRAY_LOCATION_ASSET"] = _coreDir;
        return psi;
    }

    public static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(XrayPath)) return "";
            using var process = Process.Start(MakePsi("version"));
            if (process == null) return "";
            var stdout = process.StandardOutput.ReadToEndAsync(ct);
            var stderr = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            var output = await stdout.ConfigureAwait(false) + "\n" + await stderr.ConfigureAwait(false);
            var first = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            var tokens = first.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return tokens.Length >= 2 ? $"{tokens[0]} {tokens[1]}" : first;
        }
        catch
        {
            return "";
        }
    }

    public async Task StartAsync(string configJson, int apiPort, CancellationToken ct = default)
    {
        await StopAsync().ConfigureAwait(false);
        if (!File.Exists(XrayPath))
            throw new InvalidOperationException("Ядро Xray не найдено: " + XrayPath);

        ClearLog();
        _apiPort = apiPort;
        Directory.CreateDirectory(CoreAssets.RunDir);
        var configPath = Path.Combine(CoreAssets.RunDir, "config.json");
        File.WriteAllText(configPath, configJson, new UTF8Encoding(false));

        var process = new Process { StartInfo = MakePsi($"run -c \"{configPath}\""), EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => AppendLog(e.Data);
        process.ErrorDataReceived += (_, e) => AppendLog(e.Data);
        process.Exited += (_, _) =>
        {
            if (_stopping) return;
            var code = -1;
            try { code = process.ExitCode; } catch { }
            UnexpectedExit?.Invoke(code);
        };

        _stopping = false;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;

        var ready = await WaitForPortAsync(process, apiPort, TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
        if (!ready)
        {
            try
            {
                using var waitCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1200));
                await process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
            }
            catch
            {
            }
            await Task.Delay(250).ConfigureAwait(false);
            var log = LogSnapshot();
            await StopAsync().ConfigureAwait(false);
            throw new InvalidOperationException(BuildError(log));
        }
        _stats = new StatsClient(apiPort);
    }

    public async Task StopAsync()
    {
        _stopping = true;
        var stats = _stats;
        _stats = null;
        stats?.Dispose();
        var process = _process;
        _process = null;
        if (process != null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try { await process.WaitForExitAsync(cts.Token).ConfigureAwait(false); } catch { }
                }
            }
            catch
            {
            }
            try { process.Dispose(); } catch { }
        }
    }

    public async Task<(long Up, long Down)> QueryTrafficAsync(CancellationToken ct = default)
    {
        var stats = _stats ?? throw new InvalidOperationException("Ядро Xray не запущено");
        var values = await stats.QueryStatsAsync("outbound>>>" + XrayConfig.ProxyTag + ">>>traffic>>>", true, ct).ConfigureAwait(false);
        long up = 0, down = 0;
        foreach (var (name, value) in values)
        {
            if (name.EndsWith(">>>uplink", StringComparison.Ordinal)) up += value;
            else if (name.EndsWith(">>>downlink", StringComparison.Ordinal)) down += value;
        }
        return (up, down);
    }

    public async Task<long> MeasureDelayAsync(Profile profile, string pingUrl, CancellationToken ct = default)
    {
        var port = GetFreePort();
        Directory.CreateDirectory(CoreAssets.RunDir);
        var configPath = Path.Combine(CoreAssets.RunDir, $"probe-{Guid.NewGuid():N}.json");
        Process? process = null;
        try
        {
            File.WriteAllText(configPath, XrayConfig.BuildDelayTestConfig(profile.OutboundJson, port), new UTF8Encoding(false));
            process = Process.Start(MakePsi($"run -c \"{configPath}\""));
            if (process == null) return -1;
            var ready = await WaitForPortAsync(process, port, TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);
            if (!ready) return -1;

            using var handler = new SocketsHttpHandler
            {
                Proxy = new WebProxy(new Uri($"socks5://127.0.0.1:{port}")),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(8),
                AllowAutoRedirect = false
            };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(12));
            var sw = Stopwatch.StartNew();
            using var response = await http.GetAsync(pingUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return response.StatusCode == HttpStatusCode.NoContent || response.IsSuccessStatusCode
                ? sw.ElapsedMilliseconds
                : -1;
        }
        catch
        {
            return -1;
        }
        finally
        {
            if (process != null)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                    }
                }
                catch
                {
                }
                try { process.Dispose(); } catch { }
            }
            try { File.Delete(configPath); } catch { }
        }
    }

    private static async Task<bool> WaitForPortAsync(Process process, int port, TimeSpan timeout, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout && !ct.IsCancellationRequested)
        {
            if (process.HasExited) return false;
            try
            {
                using var client = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(400);
                await client.ConnectAsync(IPAddress.Loopback, port, cts.Token).ConfigureAwait(false);
                if (client.Connected) return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return false;
            }
            catch
            {
            }
            try { await Task.Delay(120, ct).ConfigureAwait(false); } catch { return false; }
        }
        return false;
    }

    private static string BuildError(string log)
    {
        var lines = log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return "Ядро Xray не запустилось";
        var interesting = lines.Where(l => l.Contains("Failed", StringComparison.OrdinalIgnoreCase)
                                           || l.Contains("error", StringComparison.OrdinalIgnoreCase)
                                           || l.Contains("fail", StringComparison.OrdinalIgnoreCase)
                                           || l.Contains("denied", StringComparison.OrdinalIgnoreCase)
                                           || l.Contains("administrator", StringComparison.OrdinalIgnoreCase)).ToArray();
        var text = interesting.Length > 0 ? string.Join(" | ", interesting.TakeLast(3)) : string.Join(" | ", lines.TakeLast(2));
        return text.Length > 350 ? text[^350..] : text;
    }
}
