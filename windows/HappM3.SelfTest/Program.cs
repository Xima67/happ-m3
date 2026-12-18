using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using HappM3.Core;

namespace HappM3.SelfTest;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private const string VlessReality =
        "vless://11111111-2222-3333-4444-555555555555@example.com:443" +
        "?encryption=none&flow=xtls-rprx-vision&security=reality&sni=www.example.com" +
        "&fp=chrome&pbk=Z84J2IelR9ch3k8VtlVhhs5ycBUlXA7wHBWcBrjqnAw&sid=6ba85179e30d4fc2" +
        "&spx=%2F&type=tcp#%D0%A2%D0%BE%D0%BA%D0%B8%D0%BE";

    private const string VlessWs =
        "vless://aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee@ws.example.com:443" +
        "?encryption=none&security=tls&sni=ws.example.com&type=ws&host=ws.example.com" +
        "&path=%2Fpath%3Fed%3D2048#WS%20Server";

    private const string TrojanLink =
        "trojan://p%40ssw0rd@t.example.com:8443?security=tls&sni=t.example.com&type=grpc" +
        "&serviceName=grpc-svc&mode=multi#Trojan%20gRPC";

    private static string SsSip002()
    {
        var user = Convert.ToBase64String(Encoding.UTF8.GetBytes("aes-256-gcm:secret")).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"ss://{user}@ss.example.com:8388#SS%20Node";
    }

    private static string SsLegacy()
    {
        var body = Convert.ToBase64String(Encoding.UTF8.GetBytes("chacha20-ietf-poly1305:pass@legacy.example.com:443"));
        return $"ss://{body}#Legacy";
    }

    private static string VmessLink()
    {
        var json = new JsonObject
        {
            ["v"] = "2", ["ps"] = "VMess WS", ["add"] = "vm.example.com", ["port"] = "443",
            ["id"] = "12345678-1234-1234-1234-123456789012", ["aid"] = "0", ["scy"] = "auto",
            ["net"] = "ws", ["type"] = "none", ["host"] = "vm.example.com", ["path"] = "/vm",
            ["tls"] = "tls", ["sni"] = "vm.example.com", ["fp"] = "chrome"
        };
        return "vmess://" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json.ToJsonString()));
    }

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var samplesDir = Path.Combine(FindWindowsRoot(), "samples");
        var coreDir = @"C:\tools\xray";
        var runLive = true;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--samples" && i + 1 < args.Length) samplesDir = args[++i];
            else if (args[i] == "--core" && i + 1 < args.Length) coreDir = args[++i];
            else if (args[i] == "--no-live") runLive = false;
        }

        Run("parser and config tests", ParserAndConfigTests);
        Run("write sample configs", () => WriteSamples(samplesDir));
        if (runLive)
        {
            await RunAsync("live xray tests", () => LiveTests(coreDir));
        }

        Console.WriteLine();
        Console.WriteLine($"PASSED: {_passed}, FAILED: {_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static string FindWindowsRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && dir != null; i++)
        {
            if (Directory.Exists(Path.Combine(dir, "HappM3.Core"))) return dir;
            dir = Path.GetDirectoryName(dir);
        }
        return Directory.GetCurrentDirectory();
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"[OK] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static async Task RunAsync(string name, Func<Task> test)
    {
        try
        {
            await test();
            Console.WriteLine($"[OK] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
        _passed++;
    }

    private static void Eq<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{message}: expected '{expected}', got '{actual}'");
        _passed++;
    }

    private static JsonObject Out(Profile p) => (JsonObject)JsonNode.Parse(p.OutboundJson)!;

    private static void ParserAndConfigTests()
    {
        var reality = LinkParser.ParseLink(VlessReality) ?? throw new Exception("vless reality not parsed");
        Eq("Токио", reality.Name, "reality name");
        Eq("vless", reality.Protocol, "reality protocol");
        Eq("example.com", reality.Address, "reality address");
        Eq(443, reality.Port, "reality port");
        var outR = Out(reality);
        Eq("vless", (string?)outR["protocol"], "reality outbound protocol");
        var user = outR["settings"]!["vnext"]![0]!["users"]![0]!;
        Eq("11111111-2222-3333-4444-555555555555", (string?)user["id"], "reality id");
        Eq("none", (string?)user["encryption"], "reality encryption");
        Eq("xtls-rprx-vision", (string?)user["flow"], "reality flow");
        var stream = outR["streamSettings"]!;
        Eq("tcp", (string?)stream["network"], "reality network");
        Eq("reality", (string?)stream["security"], "reality security");
        var rs = stream["realitySettings"]!;
        Eq("www.example.com", (string?)rs["serverName"], "reality sni");
        Eq("chrome", (string?)rs["fingerprint"], "reality fp");
        Eq("Z84J2IelR9ch3k8VtlVhhs5ycBUlXA7wHBWcBrjqnAw", (string?)rs["publicKey"], "reality pbk");
        Eq("6ba85179e30d4fc2", (string?)rs["shortId"], "reality sid");
        Eq("/", (string?)rs["spiderX"], "reality spx");

        var ws = LinkParser.ParseLink(VlessWs) ?? throw new Exception("vless ws not parsed");
        Eq("WS Server", ws.Name, "ws name");
        Eq(443, ws.Port, "ws port");
        var streamWs = Out(ws)["streamSettings"]!;
        Eq("ws", (string?)streamWs["network"], "ws network");
        Eq("tls", (string?)streamWs["security"], "ws security");
        Eq("ws.example.com", (string?)streamWs["tlsSettings"]!["serverName"], "ws sni");
        Eq("/path?ed=2048", (string?)streamWs["wsSettings"]!["path"], "ws path");
        Eq("ws.example.com", (string?)streamWs["wsSettings"]!["host"], "ws host");

        var trojan = LinkParser.ParseLink(TrojanLink) ?? throw new Exception("trojan not parsed");
        Eq("Trojan gRPC", trojan.Name, "trojan name");
        Eq("trojan", trojan.Protocol, "trojan protocol");
        Eq(8443, trojan.Port, "trojan port");
        var outT = Out(trojan);
        Eq("trojan", (string?)outT["protocol"], "trojan outbound protocol");
        var server = outT["settings"]!["servers"]![0]!;
        Eq("p@ssw0rd", (string?)server["password"], "trojan password");
        Eq("t.example.com", (string?)server["address"], "trojan address");
        var streamT = outT["streamSettings"]!;
        Eq("grpc", (string?)streamT["network"], "trojan network");
        Eq("tls", (string?)streamT["security"], "trojan security");
        var grpc = streamT["grpcSettings"]!;
        Eq("grpc-svc", (string?)grpc["serviceName"], "grpc serviceName");
        Eq(true, (bool?)grpc["multiMode"], "grpc multiMode");

        var vmess = LinkParser.ParseLink(VmessLink()) ?? throw new Exception("vmess not parsed");
        Eq("VMess WS", vmess.Name, "vmess name");
        Eq("vmess", vmess.Protocol, "vmess protocol");
        Eq("vm.example.com", vmess.Address, "vmess address");
        Eq(443, vmess.Port, "vmess port");
        var outV = Out(vmess);
        Eq("vmess", (string?)outV["protocol"], "vmess outbound protocol");
        var vuser = outV["settings"]!["vnext"]![0]!["users"]![0]!;
        Eq("12345678-1234-1234-1234-123456789012", (string?)vuser["id"], "vmess id");
        Eq(0, (int?)vuser["alterId"], "vmess alterId");
        Eq("auto", (string?)vuser["security"], "vmess security");
        var streamV = outV["streamSettings"]!;
        Eq("ws", (string?)streamV["network"], "vmess network");
        Eq("tls", (string?)streamV["security"], "vmess security tls");
        Eq("/vm", (string?)streamV["wsSettings"]!["path"], "vmess path");
        Eq("vm.example.com", (string?)streamV["wsSettings"]!["host"], "vmess host");

        var sip = LinkParser.ParseLink(SsSip002()) ?? throw new Exception("ss sip002 not parsed");
        Eq("SS Node", sip.Name, "ss sip name");
        Eq("ss", sip.Protocol, "ss protocol");
        Eq("ss.example.com", sip.Address, "ss address");
        Eq(8388, sip.Port, "ss port");
        var s1 = Out(sip)["settings"]!["servers"]![0]!;
        Eq("aes-256-gcm", (string?)s1["method"], "ss method");
        Eq("secret", (string?)s1["password"], "ss password");

        var legacy = LinkParser.ParseLink(SsLegacy()) ?? throw new Exception("ss legacy not parsed");
        Eq("Legacy", legacy.Name, "ss legacy name");
        Eq("legacy.example.com", legacy.Address, "ss legacy address");
        Eq(443, legacy.Port, "ss legacy port");
        var s2 = Out(legacy)["settings"]!["servers"]![0]!;
        Eq("chacha20-ietf-poly1305", (string?)s2["method"], "ss legacy method");
        Eq("pass", (string?)s2["password"], "ss legacy password");

        var lines = new[]
        {
            VlessReality, VlessWs, VmessLink(), TrojanLink, SsSip002(), SsLegacy(), VlessReality, "not a link"
        };
        var plain = string.Join("\n", lines);
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(plain));
        var fromB64 = LinkParser.ParseLinks(encoded);
        Eq(6, fromB64.Count, "base64 subscription count");
        Eq(6, fromB64.Select(p => p.Id).Distinct().Count(), "unique ids");
        Check(fromB64.Select(p => p.Id).SequenceEqual(LinkParser.ParseLinks(plain).Select(p => p.Id)), "plain/b64 ids equal");

        Check(LinkParser.ParseLink("http://example.com") == null, "http rejected");
        Check(LinkParser.ParseLink("vless://") == null, "empty vless rejected");
        Check(LinkParser.ParseLink("vless://uuid@example.com:notaport") == null, "bad port rejected");
        Check(LinkParser.ParseLink("trojan://@example.com:443") == null, "empty trojan password rejected");
        Check(LinkParser.ParseLink("ss://" + Convert.ToBase64String(Encoding.UTF8.GetBytes("garbage"))) == null, "bad ss rejected");
        Check(LinkParser.ParseLinks("   ").Count == 0, "blank lines rejected");
        Check(LinkParser.ParseLinks("just some text").Count == 0, "plain text rejected");

        Eq("a+b c", LinkParser.PercentDecode("a+b%20c"), "percent decoding plus");
        Eq("Токио", LinkParser.PercentDecode("%D0%A2%D0%BE%D0%BA%D0%B8%D0%BE"), "percent decoding utf8");

        var vpn = (JsonObject)JsonNode.Parse(XrayConfig.BuildVpnConfig(reality.OutboundJson, 1400, 10900))!;
        var inbounds = vpn["inbounds"]!.AsArray();
        Eq(2, inbounds.Count, "vpn inbounds count");
        var tun = inbounds[1]!;
        Eq("tun", (string?)tun["protocol"], "tun protocol");
        Eq("tun", (string?)tun["tag"], "tun tag");
        Eq(1400, (int?)tun["settings"]!["mtu"], "tun MTU");
        Eq("HappM3", (string?)tun["settings"]!["name"], "tun name");
        Eq("10.250.0.1/30", (string?)tun["settings"]!["gateway"]![0], "tun gateway");
        Eq("0.0.0.0/0", (string?)tun["settings"]!["autoSystemRoutingTable"]![0], "tun routes");
        Eq("auto", (string?)tun["settings"]!["autoOutboundsInterface"], "tun outbound iface");
        Eq("dns", (string?)tun["settings"]!["autoSystemWfpBlockLeak"]![0], "tun wfp dns");
        Eq("misconfigtun", (string?)tun["settings"]!["autoSystemWfpBlockLeak"]![1], "tun wfp misconfig");
        var outbounds = vpn["outbounds"]!.AsArray();
        Eq("proxy", (string?)outbounds[0]!["tag"], "proxy tag");
        Eq("vless", (string?)outbounds[0]!["protocol"], "proxy protocol");
        var tags = outbounds.Select(o => (string?)o!["tag"]).ToList();
        Check(new[] { "proxy", "direct", "block", "dns-out" }.All(tags.Contains), "outbound tags present");
        Eq(true, (bool?)vpn["policy"]!["system"]!["statsOutboundUplink"], "stats uplink policy");
        Eq(true, (bool?)vpn["policy"]!["system"]!["statsOutboundDownlink"], "stats downlink policy");
        Check(vpn["routing"]!["rules"]!.AsArray().Count >= 5, "routing rules >= 5");
        Eq("dns-query", (string?)vpn["dns"]!["tag"], "dns tag");
        Check(vpn["dns"]!["servers"]!.AsArray().Count >= 1, "dns servers present");
        Eq("api", (string?)vpn["api"]!["tag"], "api tag present");
        Eq("StatsService", (string?)vpn["api"]!["services"]![0], "api stats service");
        Eq(10900, (int?)vpn["inbounds"]![0]!["port"], "api inbound port");

        var proxy = (JsonObject)JsonNode.Parse(XrayConfig.BuildProxyConfig(trojan.OutboundJson, 10900, 10808, 10809))!;
        Eq(3, proxy["inbounds"]!.AsArray().Count, "proxy inbounds count");
        Eq("socks", (string?)proxy["inbounds"]![1]!["protocol"], "proxy socks inbound");
        Eq("http", (string?)proxy["inbounds"]![2]!["protocol"], "proxy http inbound");
        Eq("proxy", (string?)proxy["outbounds"]![0]!["tag"], "proxy outbound tag");
        Eq("trojan", (string?)proxy["outbounds"]![0]!["protocol"], "proxy outbound protocol");

        var delay = (JsonObject)JsonNode.Parse(XrayConfig.BuildDelayTestConfig(trojan.OutboundJson, 10810))!;
        var delayOut = delay["outbounds"]!.AsArray();
        Eq(1, delayOut.Count, "delay outbounds count");
        Eq("proxy", (string?)delayOut[0]!["tag"], "delay tag");
        Eq("trojan", (string?)delayOut[0]!["protocol"], "delay protocol");
        Eq(10810, (int?)delay["inbounds"]![0]!["port"], "delay socks port");

        // Color helpers
        Eq("#6750A4", ColorUtil.NormalizeHex("6750a4"), "hex normalize");
        var hsl = ColorUtil.HexToHsl("#6750A4");
        var roundTrip = ColorUtil.HslToHex(hsl.H, hsl.S, hsl.L);
        Eq("#6750A4", roundTrip, "hsl roundtrip");
        Eq("1.00 КБ", Format.FormatBytes(1024), "format bytes");
        Eq("00:01:01", Format.FormatDuration(61000), "format duration");
    }

    private static void WriteSamples(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir, "win-*.json")) File.Delete(old);
        var profiles = new (string Name, Profile Profile)[]
        {
            ("01-vless-reality", LinkParser.ParseLink(VlessReality)!),
            ("02-vless-ws", LinkParser.ParseLink(VlessWs)!),
            ("03-vmess-ws", LinkParser.ParseLink(VmessLink())!),
            ("04-trojan-grpc", LinkParser.ParseLink(TrojanLink)!),
            ("05-ss-sip002", LinkParser.ParseLink(SsSip002())!),
            ("06-ss-legacy", LinkParser.ParseLink(SsLegacy())!)
        };
        foreach (var (name, profile) in profiles)
        {
            File.WriteAllText(Path.Combine(dir, $"win-{name}-tun.json"),
                XrayConfig.BuildVpnConfig(profile.OutboundJson, 1500, 10900), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, $"win-{name}-proxy.json"),
                XrayConfig.BuildProxyConfig(profile.OutboundJson, 10900, 10808, 10809), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, $"win-{name}-probe.json"),
                XrayConfig.BuildDelayTestConfig(profile.OutboundJson, 10810), new UTF8Encoding(false));
        }
        Check(Directory.GetFiles(dir, "win-*.json").Length == 18, "18 sample configs written");
    }

    private static async Task LiveTests(string coreDir)
    {
        var core = new XrayCore(coreDir);
        var version = await core.GetVersionAsync();
        Check(version.StartsWith("Xray "), $"core version: '{version}'");
        Console.WriteLine($"    {version}");

        await using var server = new MiniHttpServer();

        var freedomOutbound = "{\"tag\":\"proxy\",\"protocol\":\"freedom\"}";

        // Proxy-mode config with a freedom outbound: socks/http inbounds must start and pass traffic.
        var apiPort = XrayCore.GetFreePort();
        var socksPort = XrayCore.GetFreePort();
        var httpPort = XrayCore.GetFreePort();
        var proxyConfig = XrayConfig.BuildProxyConfig(freedomOutbound, apiPort, socksPort, httpPort);
        await core.StartAsync(proxyConfig, apiPort);
        try
        {
            using var socksHandler = new SocketsHttpHandler
            {
                Proxy = new WebProxy(new Uri($"socks5://127.0.0.1:{socksPort}")),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            };
            using var socksHttp = new HttpClient(socksHandler) { Timeout = TimeSpan.FromSeconds(8) };
            var resp = await socksHttp.GetAsync($"http://127.0.0.1:{server.Port}/generate_204");
            Eq(HttpStatusCode.NoContent, resp.StatusCode, "proxy mode socks request");

            using var httpHandler = new SocketsHttpHandler
            {
                Proxy = new WebProxy(new Uri($"http://127.0.0.1:{httpPort}")),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            };
            using var plainHttp = new HttpClient(httpHandler) { Timeout = TimeSpan.FromSeconds(8) };
            var resp2 = await plainHttp.GetAsync($"http://127.0.0.1:{server.Port}/generate_204");
            Eq(HttpStatusCode.NoContent, resp2.StatusCode, "proxy mode http request");
        }
        finally
        {
            await core.StopAsync();
        }

        // Stats gRPC: custom config with socks-in routed straight into the freedom outbound tagged "proxy".
        var apiPort2 = XrayCore.GetFreePort();
        var socksPort2 = XrayCore.GetFreePort();
        var statsConfig = new JsonObject
        {
            ["log"] = new JsonObject { ["loglevel"] = "warning" },
            ["api"] = new JsonObject { ["tag"] = "api", ["services"] = new JsonArray("StatsService") },
            ["stats"] = new JsonObject(),
            ["policy"] = new JsonObject
            {
                ["system"] = new JsonObject { ["statsOutboundUplink"] = true, ["statsOutboundDownlink"] = true }
            },
            ["inbounds"] = new JsonArray(
                new JsonObject
                {
                    ["tag"] = "api-in", ["protocol"] = "dokodemo-door", ["listen"] = "127.0.0.1", ["port"] = apiPort2,
                    ["settings"] = new JsonObject { ["address"] = "127.0.0.1" }
                },
                new JsonObject
                {
                    ["tag"] = "socks-in", ["protocol"] = "socks", ["listen"] = "127.0.0.1", ["port"] = socksPort2,
                    ["settings"] = new JsonObject { ["auth"] = "noauth", ["udp"] = true }
                }),
            ["outbounds"] = new JsonArray(new JsonObject { ["tag"] = "proxy", ["protocol"] = "freedom" }),
            ["routing"] = new JsonObject
            {
                ["rules"] = new JsonArray(
                    new JsonObject { ["type"] = "field", ["inboundTag"] = new JsonArray("api-in"), ["outboundTag"] = "api" },
                    new JsonObject { ["type"] = "field", ["inboundTag"] = new JsonArray("socks-in"), ["outboundTag"] = "proxy" })
            }
        }.ToJsonString();

        await core.StartAsync(statsConfig, apiPort2);
        try
        {
            using var socksHandler = new SocketsHttpHandler
            {
                Proxy = new WebProxy(new Uri($"socks5://127.0.0.1:{socksPort2}")),
                UseProxy = true,
                ConnectTimeout = TimeSpan.FromSeconds(5)
            };
            using var socksHttp = new HttpClient(socksHandler) { Timeout = TimeSpan.FromSeconds(8) };
            var resp = await socksHttp.GetAsync($"http://127.0.0.1:{server.Port}/generate_204");
            Eq(HttpStatusCode.NoContent, resp.StatusCode, "stats test request");
            await Task.Delay(150);

            var (up, down) = await core.QueryTrafficAsync();
            Check(up > 0, $"uplink stat > 0 (got {up})");
            Check(down > 0, $"downlink stat > 0 (got {down})");
            var (up2, down2) = await core.QueryTrafficAsync();
            Check(up2 == 0 && down2 == 0, $"stats reset after query (got {up2}/{down2})");
        }
        finally
        {
            await core.StopAsync();
        }

        // Delay probe via local HTTP 204 server and freedom outbound.
        var fakeProfile = new Profile { Id = "x", Name = "local", Protocol = "freedom", Address = "127.0.0.1", Port = server.Port, OutboundJson = freedomOutbound, RawLink = "" };
        var delay = await core.MeasureDelayAsync(fakeProfile, $"http://127.0.0.1:{server.Port}/generate_204");
        Check(delay >= 0 && delay < 10000, $"delay probe result {delay} ms");
        Console.WriteLine($"    delay probe: {delay} ms");

        // Stop must make IsRunning false.
        Check(!core.IsRunning, "core stopped");
    }

    private sealed class MiniHttpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();

        public int Port { get; }

        public MiniHttpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptLoop();
        }

        private async Task AcceptLoop()
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    _ = HandleAsync(client);
                }
                catch
                {
                    break;
                }
            }
        }

        private static async Task HandleAsync(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    var buffer = new byte[4096];
                    var sb = new StringBuilder();
                    while (!sb.ToString().Contains("\r\n\r\n"))
                    {
                        var n = await stream.ReadAsync(buffer);
                        if (n <= 0) break;
                        sb.Append(Encoding.ASCII.GetString(buffer, 0, n));
                        if (sb.Length > 32768) break;
                    }
                    var response = "HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                    var bytes = Encoding.ASCII.GetBytes(response);
                    await stream.WriteAsync(bytes);
                    await stream.FlushAsync();
                }
            }
            catch
            {
            }
        }

        public ValueTask DisposeAsync()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            _cts.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
