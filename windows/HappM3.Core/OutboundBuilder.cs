using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HappM3.Core;

public static class OutboundBuilder
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string Ser(JsonNode node) => node.ToJsonString(JsonOpts);

    private static JsonArray Arr(IEnumerable<string> items) =>
        new(items.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());

    private static string? Get(IReadOnlyDictionary<string, string> p, string key) =>
        p.TryGetValue(key, out var value) ? value : null;

    private static bool ParseBool(string? v) =>
        v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);

    public static string? OptString(JsonObject json, string key)
    {
        if (!json.TryGetPropertyValue(key, out var node) || node is null) return "";
        if (node is JsonValue value)
        {
            if (value.TryGetValue<string>(out var s)) return s;
            return node.ToJsonString();
        }
        return "";
    }

    private static JsonObject BaseOutbound(string protocol) => new()
    {
        ["tag"] = "proxy",
        ["protocol"] = protocol,
        ["mux"] = new JsonObject { ["enabled"] = false }
    };

    public static string? Vless(string uuid, string address, int port, IReadOnlyDictionary<string, string> p)
    {
        try
        {
            var user = new JsonObject { ["id"] = uuid };
            var encryption = Get(p, "encryption");
            user["encryption"] = string.IsNullOrWhiteSpace(encryption) ? "none" : encryption;
            var flow = Get(p, "flow");
            if (!string.IsNullOrWhiteSpace(flow)) user["flow"] = flow;
            user["level"] = 0;

            var outbound = BaseOutbound("vless");
            outbound["settings"] = new JsonObject
            {
                ["vnext"] = new JsonArray(new JsonObject
                {
                    ["address"] = address,
                    ["port"] = port,
                    ["users"] = new JsonArray(user)
                })
            };
            outbound["streamSettings"] = StreamSettings(p, "none", address);
            return Ser(outbound);
        }
        catch
        {
            return null;
        }
    }

    public static string? Vmess(JsonObject json)
    {
        try
        {
            var address = OptString(json, "add").Trim();
            var portText = OptString(json, "port").Trim();
            if (address.Length == 0 || !int.TryParse(portText, out var port) || port < 1 || port > 65535) return null;
            var uuid = OptString(json, "id").Trim();
            if (uuid.Length == 0) return null;

            var p = new Dictionary<string, string>();
            AddIf(p, "type", OptString(json, "net").Trim());
            AddIf(p, "headerType", OptString(json, "type").Trim());
            AddIf(p, "host", OptString(json, "host").Trim());
            AddIf(p, "path", OptString(json, "path").Trim());
            AddIf(p, "security", OptString(json, "tls").Trim());
            AddIf(p, "sni", OptString(json, "sni").Trim());
            AddIf(p, "alpn", OptString(json, "alpn").Trim());
            AddIf(p, "fp", OptString(json, "fp").Trim());
            AddIf(p, "scy", OptString(json, "scy").Trim());
            AddIf(p, "aid", OptString(json, "aid").Trim());

            var alterId = 0;
            if (p.TryGetValue("aid", out var aidText)) int.TryParse(aidText, out alterId);

            var user = new JsonObject
            {
                ["id"] = uuid,
                ["alterId"] = alterId,
                ["security"] = p.TryGetValue("scy", out var scy) && !string.IsNullOrWhiteSpace(scy) ? scy : "auto",
                ["level"] = 0
            };

            var outbound = BaseOutbound("vmess");
            outbound["settings"] = new JsonObject
            {
                ["vnext"] = new JsonArray(new JsonObject
                {
                    ["address"] = address,
                    ["port"] = port,
                    ["users"] = new JsonArray(user)
                })
            };
            outbound["streamSettings"] = StreamSettings(p, "none", address);
            return Ser(outbound);
        }
        catch
        {
            return null;
        }
    }

    public static string? Trojan(string password, string address, int port, IReadOnlyDictionary<string, string> p)
    {
        try
        {
            var server = new JsonObject
            {
                ["address"] = address,
                ["port"] = port,
                ["password"] = password
            };
            var flow = Get(p, "flow");
            if (!string.IsNullOrWhiteSpace(flow)) server["flow"] = flow;

            var outbound = BaseOutbound("trojan");
            outbound["settings"] = new JsonObject { ["servers"] = new JsonArray(server) };
            outbound["streamSettings"] = StreamSettings(p, "tls", address);
            return Ser(outbound);
        }
        catch
        {
            return null;
        }
    }

    public static string? Shadowsocks(string method, string password, string address, int port)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(method) || string.IsNullOrWhiteSpace(address) || port < 1 || port > 65535)
                return null;
            var outbound = BaseOutbound("shadowsocks");
            outbound["settings"] = new JsonObject
            {
                ["servers"] = new JsonArray(new JsonObject
                {
                    ["address"] = address,
                    ["port"] = port,
                    ["method"] = method,
                    ["password"] = password
                })
            };
            outbound["streamSettings"] = new JsonObject { ["network"] = "tcp" };
            return Ser(outbound);
        }
        catch
        {
            return null;
        }
    }

    private static void AddIf(Dictionary<string, string> map, string key, string? value)
    {
        if (!string.IsNullOrEmpty(value)) map[key] = value;
    }

    private static JsonObject StreamSettings(IReadOnlyDictionary<string, string> p, string defaultSecurity, string address)
    {
        var stream = new JsonObject();
        var networkRaw = (Get(p, "type") ?? "").Trim().ToLowerInvariant();
        if (networkRaw.Length == 0) networkRaw = "tcp";
        var network = networkRaw switch
        {
            "tcp" or "raw" => "tcp",
            "http" or "h2" => "h2",
            _ => networkRaw
        };
        stream["network"] = network;

        switch (network)
        {
            case "tcp":
            {
                var tcp = new JsonObject();
                var headerType = NormalizeHeaderType(Get(p, "headerType"));
                if (headerType == "http")
                {
                    var path = Get(p, "path");
                    var request = new JsonObject
                    {
                        ["path"] = Arr(new[] { string.IsNullOrWhiteSpace(path) ? "/" : path })
                    };
                    var host = Get(p, "host");
                    if (!string.IsNullOrWhiteSpace(host))
                    {
                        request["headers"] = new JsonObject { ["Host"] = Arr(new[] { host }) };
                    }
                    tcp["header"] = new JsonObject { ["type"] = "http", ["request"] = request };
                }
                else if (headerType.Length > 0)
                {
                    tcp["header"] = new JsonObject { ["type"] = headerType };
                }
                stream["tcpSettings"] = tcp;
                break;
            }
            case "kcp":
            {
                var kcp = new JsonObject();
                var headerType = NormalizeHeaderType(Get(p, "headerType"));
                if (headerType.Length > 0)
                {
                    var header = new JsonObject { ["type"] = headerType };
                    var host = Get(p, "host");
                    if (headerType == "dns" && !string.IsNullOrWhiteSpace(host)) header["host"] = host;
                    kcp["header"] = header;
                }
                var seed = Get(p, "seed");
                if (!string.IsNullOrWhiteSpace(seed)) kcp["seed"] = seed;
                stream["kcpSettings"] = kcp;
                break;
            }
            case "ws":
            {
                var ws = new JsonObject();
                var path = Get(p, "path");
                ws["path"] = string.IsNullOrWhiteSpace(path) ? "/" : path;
                var host = Get(p, "host");
                if (!string.IsNullOrWhiteSpace(host)) ws["host"] = host;
                stream["wsSettings"] = ws;
                break;
            }
            case "httpupgrade":
            {
                var hu = new JsonObject();
                var path = Get(p, "path");
                hu["path"] = string.IsNullOrWhiteSpace(path) ? "/" : path;
                var host = Get(p, "host");
                if (!string.IsNullOrWhiteSpace(host)) hu["host"] = host;
                stream["httpupgradeSettings"] = hu;
                break;
            }
            case "xhttp":
            {
                var xh = new JsonObject();
                var path = Get(p, "path");
                xh["path"] = string.IsNullOrWhiteSpace(path) ? "/" : path;
                var host = Get(p, "host");
                if (!string.IsNullOrWhiteSpace(host)) xh["host"] = host;
                var mode = Get(p, "mode");
                if (!string.IsNullOrWhiteSpace(mode)) xh["mode"] = mode;
                stream["xhttpSettings"] = xh;
                break;
            }
            case "h2":
            {
                var http = new JsonObject();
                var host = Get(p, "host");
                if (!string.IsNullOrWhiteSpace(host))
                {
                    var hosts = host.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    http["host"] = Arr(hosts);
                }
                var path = Get(p, "path");
                http["path"] = string.IsNullOrWhiteSpace(path) ? "/" : path;
                stream["httpSettings"] = http;
                break;
            }
            case "grpc":
            {
                var grpc = new JsonObject();
                grpc["serviceName"] = Get(p, "serviceName") ?? "";
                grpc["multiMode"] = string.Equals(Get(p, "mode"), "multi", StringComparison.OrdinalIgnoreCase);
                var authority = Get(p, "authority");
                if (!string.IsNullOrWhiteSpace(authority)) grpc["authority"] = authority;
                stream["grpcSettings"] = grpc;
                break;
            }
        }

        var security = (Get(p, "security") ?? "").Trim().ToLowerInvariant();
        if (security.Length == 0) security = defaultSecurity;
        if (security is "tls" or "reality" or "xtls")
        {
            var sec = security == "xtls" ? "tls" : security;
            stream["security"] = sec;

            var explicitSni = Get(p, "sni");
            string? hostSni = null;
            var host = Get(p, "host");
            if (host != null)
            {
                hostSni = host.Split(',').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
            }
            var authority = Get(p, "authority");
            if (string.IsNullOrWhiteSpace(hostSni) && !string.IsNullOrWhiteSpace(authority)) hostSni = authority;
            var serverName = !string.IsNullOrWhiteSpace(explicitSni)
                ? explicitSni
                : !string.IsNullOrWhiteSpace(hostSni)
                    ? hostSni
                    : (IsIpLiteral(address) ? null : address);

            if (sec == "tls")
            {
                var tls = new JsonObject
                {
                    ["allowInsecure"] = ParseBool(Get(p, "allowInsecure")) || ParseBool(Get(p, "insecure"))
                };
                if (!string.IsNullOrEmpty(serverName)) tls["serverName"] = serverName;
                var fp = Get(p, "fp");
                if (!string.IsNullOrWhiteSpace(fp)) tls["fingerprint"] = fp;
                var alpnRaw = Get(p, "alpn");
                if (!string.IsNullOrWhiteSpace(alpnRaw))
                {
                    var alpn = alpnRaw.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    if (alpn.Count > 0) tls["alpn"] = Arr(alpn);
                }
                stream["tlsSettings"] = tls;
            }
            else
            {
                var reality = new JsonObject();
                if (!string.IsNullOrEmpty(serverName)) reality["serverName"] = serverName;
                var fp = Get(p, "fp");
                reality["fingerprint"] = string.IsNullOrWhiteSpace(fp) ? "chrome" : fp;
                var pbk = Get(p, "pbk");
                if (!string.IsNullOrWhiteSpace(pbk)) reality["publicKey"] = pbk;
                if (p.ContainsKey("sid")) reality["shortId"] = p["sid"] ?? "";
                var spx = Get(p, "spx");
                if (!string.IsNullOrWhiteSpace(spx)) reality["spiderX"] = spx;
                stream["realitySettings"] = reality;
            }
        }
        else if (security.Length > 0)
        {
            stream["security"] = security;
        }
        return stream;
    }

    private static string NormalizeHeaderType(string? value)
    {
        var v = (value ?? "").Trim().ToLowerInvariant();
        return v == "none" ? "" : v;
    }

    private static bool IsIpLiteral(string s)
    {
        if (s.Contains(':')) return true;
        var parts = s.Split('.');
        if (parts.Length != 4) return false;
        foreach (var part in parts)
        {
            if (!int.TryParse(part, out var v) || v < 0 || v > 255) return false;
        }
        return true;
    }
}
