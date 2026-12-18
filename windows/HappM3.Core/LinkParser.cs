using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace HappM3.Core;

public static class LinkParser
{
    public static List<Profile> ParseLinks(string text)
    {
        var content = NormalizeContent(text);
        if (string.IsNullOrWhiteSpace(content)) return new List<Profile>();
        var result = new List<Profile>();
        var seen = new HashSet<string>();
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var profile = ParseLink(line);
            if (profile != null && seen.Add(profile.Id)) result.Add(profile);
        }
        return result;
    }

    public static Profile? ParseLink(string link)
    {
        var trimmed = link.Trim();
        try
        {
            if (StartsWith(trimmed, "vless://")) return ParseVless(trimmed);
            if (StartsWith(trimmed, "vmess://")) return ParseVmess(trimmed);
            if (StartsWith(trimmed, "trojan://")) return ParseTrojan(trimmed);
            if (StartsWith(trimmed, "ss://")) return ParseShadowsocks(trimmed);
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static bool StartsWith(string s, string prefix) =>
        s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    private static string NormalizeContent(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return "";
        if (trimmed.Contains("://")) return trimmed;
        var decoded = DecodeBase64(trimmed);
        return decoded != null && decoded.Contains("://") ? decoded : trimmed;
    }

    public static string? DecodeBase64(string input)
    {
        try
        {
            var cleaned = input.Trim()
                .Replace("\r", "").Replace("\n", "").Replace(" ", "").Replace("\t", "")
                .Replace('-', '+').Replace('_', '/');
            if (cleaned.Length == 0) return null;
            string? padded = (cleaned.Length % 4) switch
            {
                0 => cleaned,
                2 => cleaned + "==",
                3 => cleaned + "=",
                _ => null
            };
            if (padded == null) return null;
            var bytes = Convert.FromBase64String(padded);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return null;
        }
    }

    public static string PercentDecode(string s)
    {
        if (!s.Contains('%')) return s;
        var sb = new StringBuilder(s.Length);
        var bytes = new List<byte>();
        void Flush()
        {
            if (bytes.Count == 0) return;
            sb.Append(Encoding.UTF8.GetString(bytes.ToArray()));
            bytes.Clear();
        }
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '%' && i + 2 < s.Length && TryHex(s[i + 1], out var hi) && TryHex(s[i + 2], out var lo))
            {
                bytes.Add((byte)((hi << 4) | lo));
                i += 3;
                continue;
            }
            Flush();
            sb.Append(c);
            i++;
        }
        Flush();
        return sb.ToString();
    }

    private static bool TryHex(char c, out int value)
    {
        if (c >= '0' && c <= '9') { value = c - '0'; return true; }
        if (c >= 'a' && c <= 'f') { value = c - 'a' + 10; return true; }
        if (c >= 'A' && c <= 'F') { value = c - 'A' + 10; return true; }
        value = 0;
        return false;
    }

    private static Dictionary<string, string> ParseQuery(string? query)
    {
        var map = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(query)) return map;
        foreach (var pair in query.Split('&'))
        {
            if (pair.Length == 0) continue;
            var idx = pair.IndexOf('=');
            var key = idx >= 0 ? pair[..idx] : pair;
            var value = idx >= 0 ? pair[(idx + 1)..] : "";
            map[PercentDecode(key)] = PercentDecode(value);
        }
        return map;
    }

    private sealed record HostPort(string Host, int Port);

    private static HostPort? ParseHostPort(string s, int defaultPort)
    {
        var str = s.Trim();
        if (str.Length == 0) return null;
        if (str.StartsWith('['))
        {
            var end = str.IndexOf(']');
            if (end < 0) return null;
            var host = str[1..end];
            var rest = str[(end + 1)..];
            var port = defaultPort;
            if (rest.StartsWith(':'))
            {
                if (!int.TryParse(rest[1..], out port) || port < 1 || port > 65535) return null;
            }
            return new HostPort(host, port);
        }
        var idx = str.LastIndexOf(':');
        if (idx < 0) return new HostPort(str, defaultPort);
        if (str.IndexOf(':') != idx) return new HostPort(str, defaultPort);
        var h = str[..idx];
        if (h.Length == 0) return null;
        if (!int.TryParse(str[(idx + 1)..], out var p) || p < 1 || p > 65535) return null;
        return new HostPort(h, p);
    }

    private sealed record LinkParts(string UserInfo, string Host, int Port, Dictionary<string, string> Params, string Name);

    private static LinkParts? SplitLink(string link, int defaultPort)
    {
        var schemeEnd = link.IndexOf("://", StringComparison.Ordinal);
        if (schemeEnd < 0) return null;
        var rest = link[(schemeEnd + 3)..];
        var fragment = "";
        var hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            fragment = rest[(hash + 1)..];
            rest = rest[..hash];
        }
        var query = "";
        var q = rest.IndexOf('?');
        if (q >= 0)
        {
            query = rest[(q + 1)..];
            rest = rest[..q];
        }
        var at = rest.LastIndexOf('@');
        if (at < 0) return null;
        var userInfo = PercentDecode(rest[..at]);
        var hostPort = ParseHostPort(rest[(at + 1)..], defaultPort);
        if (hostPort == null) return null;
        var name = PercentDecode(fragment).Trim();
        return new LinkParts(userInfo, hostPort.Host, hostPort.Port, ParseQuery(query), name);
    }

    private static Profile? ParseVless(string link)
    {
        var parts = SplitLink(link, 443);
        if (parts == null) return null;
        var uuid = parts.UserInfo.Trim();
        if (uuid.Length == 0) return null;
        var outbound = OutboundBuilder.Vless(uuid, parts.Host, parts.Port, parts.Params);
        if (outbound == null) return null;
        var name = parts.Name.Length > 0 ? parts.Name : $"{parts.Host}:{parts.Port}";
        return BuildProfile(name, "vless", parts.Host, parts.Port, outbound, link);
    }

    private static Profile? ParseVmess(string link)
    {
        var body = link["vmess://".Length..].Trim();
        var hash = body.IndexOf('#');
        if (hash >= 0) body = body[..hash];
        var decoded = DecodeBase64(body);
        if (decoded == null) return null;
        if (JsonNode.Parse(decoded) is not JsonObject json) return null;
        var host = OutboundBuilder.OptString(json, "add").Trim();
        var portText = OutboundBuilder.OptString(json, "port").Trim();
        if (host.Length == 0 || !int.TryParse(portText, out var port) || port < 1 || port > 65535) return null;
        var uuid = OutboundBuilder.OptString(json, "id").Trim();
        if (uuid.Length == 0) return null;
        var name = OutboundBuilder.OptString(json, "ps").Trim();
        if (name.Length == 0) name = $"{host}:{port}";
        var outbound = OutboundBuilder.Vmess(json);
        if (outbound == null) return null;
        return BuildProfile(name, "vmess", host, port, outbound, link);
    }

    private static Profile? ParseTrojan(string link)
    {
        var parts = SplitLink(link, 443);
        if (parts == null) return null;
        var password = parts.UserInfo;
        if (password.Length == 0) return null;
        var outbound = OutboundBuilder.Trojan(password, parts.Host, parts.Port, parts.Params);
        if (outbound == null) return null;
        var name = parts.Name.Length > 0 ? parts.Name : $"{parts.Host}:{parts.Port}";
        return BuildProfile(name, "trojan", parts.Host, parts.Port, outbound, link);
    }

    private static Profile? ParseShadowsocks(string link)
    {
        var body = link["ss://".Length..];
        var hashIdx = body.IndexOf('#');
        var main = hashIdx >= 0 ? body[..hashIdx] : body;
        var fragment = hashIdx >= 0 ? PercentDecode(body[(hashIdx + 1)..]).Trim() : "";
        var queryIdx = main.IndexOf('?');
        if (queryIdx >= 0) main = main[..queryIdx];

        if (!main.Contains('@'))
        {
            var decoded = DecodeBase64(main);
            if (decoded == null) return null;
            var at = decoded.LastIndexOf('@');
            if (at < 0) return null;
            var userInfo = decoded[..at];
            var hp = ParseHostPort(decoded[(at + 1)..], 8388);
            if (hp == null) return null;
            return BuildSs(userInfo, hp, fragment, link);
        }
        else
        {
            var at = main.LastIndexOf('@');
            var rawUser = main[..at];
            var hp = ParseHostPort(main[(at + 1)..], 8388);
            if (hp == null) return null;
            var userInfo = PercentDecode(rawUser);
            if (!userInfo.Contains(':'))
            {
                var decoded = DecodeBase64(rawUser);
                if (decoded != null && decoded.Contains(':')) userInfo = decoded;
            }
            return BuildSs(userInfo, hp, fragment, link);
        }
    }

    private static Profile? BuildSs(string userInfo, HostPort hp, string fragment, string link)
    {
        var idx = userInfo.IndexOf(':');
        if (idx <= 0) return null;
        var method = userInfo[..idx];
        var password = userInfo[(idx + 1)..];
        var outbound = OutboundBuilder.Shadowsocks(method, password, hp.Host, hp.Port);
        if (outbound == null) return null;
        var name = fragment.Length > 0 ? fragment : $"{hp.Host}:{hp.Port}";
        return BuildProfile(name, "ss", hp.Host, hp.Port, outbound, link);
    }

    private static Profile BuildProfile(string name, string protocol, string address, int port, string outbound, string rawLink)
    {
        var raw = rawLink.Trim();
        var id = NameUuidFromBytes(Encoding.UTF8.GetBytes(raw));
        return new Profile
        {
            Id = id,
            Name = name,
            Protocol = protocol,
            Address = address,
            Port = port,
            OutboundJson = outbound,
            RawLink = raw
        };
    }

    private static string NameUuidFromBytes(byte[] data)
    {
        var hash = MD5.HashData(data);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        var sb = new StringBuilder(36);
        for (var i = 0; i < 16; i++)
        {
            if (i == 4 || i == 6 || i == 8 || i == 10) sb.Append('-');
            sb.Append(hash[i].ToString("x2"));
        }
        return sb.ToString();
    }
}
