using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HappM3.Core;

public static class XrayConfig
{
    public const string ProxyTag = "proxy";
    public const string TunTag = "tun";
    public const string ApiInboundTag = "api-in";
    public const string DnsTag = "dns-query";
    public const string SocksInboundTag = "socks-in";
    public const string HttpInboundTag = "http-in";
    public const string ProbeInboundTag = "probe-in";
    public const string DefaultTunName = "HappM3";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly string[] PrivateCidrs =
    {
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.0/8",
        "169.254.0.0/16", "100.64.0.0/10", "224.0.0.0/4",
        "::1/128", "fc00::/7", "fe80::/10", "ff00::/8"
    };

    private static readonly string[] DnsServers =
    {
        "https://1.1.1.1/dns-query",
        "https://8.8.8.8/dns-query"
    };

    private static JsonArray Arr(params string[] items) =>
        new(items.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());

    private static JsonObject LogNode() => new() { ["loglevel"] = "warning" };

    private static JsonObject PolicyNode() => new()
    {
        ["levels"] = new JsonObject
        {
            ["8"] = new JsonObject
            {
                ["handshake"] = 4,
                ["connIdle"] = 300,
                ["uplinkOnly"] = 1,
                ["downlinkOnly"] = 1
            }
        },
        ["system"] = new JsonObject
        {
            ["statsOutboundUplink"] = true,
            ["statsOutboundDownlink"] = true
        }
    };

    private static JsonObject ApiInbound(int apiPort) => new()
    {
        ["tag"] = ApiInboundTag,
        ["protocol"] = "dokodemo-door",
        ["listen"] = "127.0.0.1",
        ["port"] = apiPort,
        ["settings"] = new JsonObject { ["address"] = "127.0.0.1" }
    };

    private static JsonObject ApiRule() => new()
    {
        ["type"] = "field",
        ["inboundTag"] = Arr(ApiInboundTag),
        ["outboundTag"] = "api"
    };

    private static JsonObject ProxyOutbound(string proxyOutboundJson)
    {
        var node = JsonNode.Parse(proxyOutboundJson) as JsonObject
                   ?? throw new ArgumentException("Некорректный outbound сервера");
        node["tag"] = ProxyTag;
        return node;
    }

    private static JsonObject DirectOutbound() => new()
    {
        ["tag"] = "direct",
        ["protocol"] = "freedom",
        ["streamSettings"] = new JsonObject
        {
            ["sockopt"] = new JsonObject { ["domainStrategy"] = "UseIP" }
        }
    };

    private static JsonObject BlockOutbound() => new()
    {
        ["tag"] = "block",
        ["protocol"] = "blackhole",
        ["settings"] = new JsonObject
        {
            ["response"] = new JsonObject { ["type"] = "http" }
        }
    };

    private static JsonObject DnsOutbound() => new()
    {
        ["tag"] = "dns-out",
        ["protocol"] = "dns"
    };

    private static JsonObject PrivateIpRule() => new()
    {
        ["type"] = "field",
        ["ip"] = Arr(PrivateCidrs),
        ["outboundTag"] = "direct"
    };

    public static string BuildVpnConfig(
        string proxyOutboundJson,
        int mtu,
        int apiPort,
        string tunName = DefaultTunName,
        bool linux = false)
    {
        var clampedMtu = Math.Clamp(mtu, 576, 9000);
        var tunSettings = new JsonObject
        {
            ["name"] = tunName,
            ["desc"] = "Happ M3",
            ["mtu"] = clampedMtu,
            ["userLevel"] = 8,
            ["gateway"] = linux ? Arr("10.250.0.1/30", "fd00:250::1/126") : Arr("10.250.0.1/30"),
            ["dns"] = Arr("1.1.1.1", "8.8.8.8"),
            ["autoSystemRoutingTable"] = linux ? Arr("0.0.0.0/0", "::/0") : Arr("0.0.0.0/0"),
            ["autoOutboundsInterface"] = "auto"
        };
        if (!linux) tunSettings["autoSystemWfpBlockLeak"] = Arr("dns", "misconfigtun");
        var tunInbound = new JsonObject
        {
            ["tag"] = TunTag,
            ["protocol"] = "tun",
            ["settings"] = tunSettings,
            ["sniffing"] = new JsonObject
            {
                ["enabled"] = true,
                ["destOverride"] = Arr("http", "tls", "quic")
            }
        };

        var config = new JsonObject
        {
            ["log"] = LogNode(),
            ["api"] = new JsonObject
            {
                ["tag"] = "api",
                ["services"] = Arr("StatsService")
            },
            ["stats"] = new JsonObject(),
            ["policy"] = PolicyNode(),
            ["inbounds"] = new JsonArray(ApiInbound(apiPort), tunInbound),
            ["outbounds"] = new JsonArray(
                ProxyOutbound(proxyOutboundJson),
                DirectOutbound(),
                BlockOutbound(),
                DnsOutbound()),
            ["routing"] = new JsonObject
            {
                ["domainStrategy"] = "AsIs",
                ["rules"] = new JsonArray(
                    ApiRule(),
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["inboundTag"] = Arr(DnsTag),
                        ["outboundTag"] = ProxyTag
                    },
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["inboundTag"] = Arr(TunTag),
                        ["port"] = "53",
                        ["outboundTag"] = "dns-out"
                    },
                    PrivateIpRule(),
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["inboundTag"] = Arr(TunTag),
                        ["outboundTag"] = ProxyTag
                    })
            },
            ["dns"] = new JsonObject
            {
                ["tag"] = DnsTag,
                ["hosts"] = new JsonObject
                {
                    ["dns.google"] = "8.8.8.8",
                    ["cloudflare-dns.com"] = "1.1.1.1",
                    ["one.one.one.one"] = "1.1.1.1"
                },
                ["servers"] = Arr(DnsServers)
            }
        };
        return config.ToJsonString(JsonOpts);
    }

    public static string BuildProxyConfig(
        string proxyOutboundJson,
        int apiPort,
        int socksPort,
        int httpPort)
    {
        var config = new JsonObject
        {
            ["log"] = LogNode(),
            ["api"] = new JsonObject
            {
                ["tag"] = "api",
                ["services"] = Arr("StatsService")
            },
            ["stats"] = new JsonObject(),
            ["policy"] = PolicyNode(),
            ["inbounds"] = new JsonArray(
                ApiInbound(apiPort),
                new JsonObject
                {
                    ["tag"] = SocksInboundTag,
                    ["protocol"] = "socks",
                    ["listen"] = "127.0.0.1",
                    ["port"] = socksPort,
                    ["settings"] = new JsonObject
                    {
                        ["auth"] = "noauth",
                        ["udp"] = true
                    }
                },
                new JsonObject
                {
                    ["tag"] = HttpInboundTag,
                    ["protocol"] = "http",
                    ["listen"] = "127.0.0.1",
                    ["port"] = httpPort,
                    ["settings"] = new JsonObject()
                }),
            ["outbounds"] = new JsonArray(
                ProxyOutbound(proxyOutboundJson),
                DirectOutbound(),
                BlockOutbound()),
            ["routing"] = new JsonObject
            {
                ["domainStrategy"] = "AsIs",
                ["rules"] = new JsonArray(
                    ApiRule(),
                    PrivateIpRule(),
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["inboundTag"] = Arr(SocksInboundTag, HttpInboundTag),
                        ["outboundTag"] = ProxyTag
                    })
            }
        };
        return config.ToJsonString(JsonOpts);
    }

    public static string BuildDelayTestConfig(string proxyOutboundJson, int socksPort)
    {
        var config = new JsonObject
        {
            ["log"] = LogNode(),
            ["inbounds"] = new JsonArray(new JsonObject
            {
                ["tag"] = ProbeInboundTag,
                ["protocol"] = "socks",
                ["listen"] = "127.0.0.1",
                ["port"] = socksPort,
                ["settings"] = new JsonObject
                {
                    ["auth"] = "noauth",
                    ["udp"] = false
                }
            }),
            ["outbounds"] = new JsonArray(ProxyOutbound(proxyOutboundJson))
        };
        return config.ToJsonString(JsonOpts);
    }
}
