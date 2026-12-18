using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace HappM3.Core;

public sealed class StatsClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _uri;

    public StatsClient(int apiPort)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(1),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30)
        };
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(3)
        };
        _uri = new Uri($"http://127.0.0.1:{apiPort}/xray.app.stats.command.StatsService/QueryStats");
    }

    public async Task<Dictionary<string, long>> QueryStatsAsync(string pattern, bool reset, CancellationToken ct = default)
    {
        var payload = BuildQueryStatsRequest(pattern, reset);
        var body = FrameGrpc(payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, _uri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(body)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        request.Headers.TryAddWithoutValidation("TE", "trailers");

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);

        if (response.TrailingHeaders.TryGetValues("grpc-status", out var statusValues))
        {
            var status = statusValues.FirstOrDefault();
            if (!string.IsNullOrEmpty(status) && status != "0")
            {
                var message = response.TrailingHeaders.TryGetValues("grpc-message", out var msgValues)
                    ? Uri.UnescapeDataString(msgValues.FirstOrDefault() ?? "")
                    : "";
                throw new InvalidOperationException($"gRPC error {status}: {message}");
            }
        }

        var result = new Dictionary<string, long>();
        var offset = 0;
        var messageIndex = 0;
        while (offset + 5 <= bytes.Length)
        {
            var compressed = bytes[offset];
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset + 1, 4));
            offset += 5;
            if (length < 0 || offset + length > bytes.Length) break;
            if (compressed == 0 && messageIndex == 0)
            {
                ParseQueryStatsResponse(bytes.AsSpan(offset, length), result);
            }
            offset += length;
            messageIndex++;
        }
        return result;
    }

    private static byte[] BuildQueryStatsRequest(string pattern, bool reset)
    {
        using var ms = new MemoryStream();
        WriteString(ms, 1, pattern ?? "");
        if (reset)
        {
            ms.WriteByte((byte)((2 << 3) | 0));
            ms.WriteByte(1);
        }
        return ms.ToArray();
    }

    private static byte[] FrameGrpc(byte[] message)
    {
        var framed = new byte[5 + message.Length];
        framed[0] = 0;
        BinaryPrimitives.WriteUInt32BigEndian(framed.AsSpan(1, 4), (uint)message.Length);
        message.CopyTo(framed, 5);
        return framed;
    }

    private static void WriteVarint(Stream s, ulong value)
    {
        while (value >= 0x80)
        {
            s.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        s.WriteByte((byte)value);
    }

    private static void WriteString(Stream s, int field, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        s.WriteByte((byte)((field << 3) | 2));
        WriteVarint(s, (ulong)bytes.Length);
        s.Write(bytes, 0, bytes.Length);
    }

    private static bool TryReadVarint(ReadOnlySpan<byte> buf, ref int pos, out ulong value)
    {
        value = 0;
        var shift = 0;
        while (pos < buf.Length && shift < 64)
        {
            var b = buf[pos++];
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    private static bool SkipField(ReadOnlySpan<byte> buf, ref int pos, int wireType)
    {
        switch (wireType)
        {
            case 0:
                return TryReadVarint(buf, ref pos, out _);
            case 1:
                pos += 8;
                return pos <= buf.Length;
            case 2:
                if (!TryReadVarint(buf, ref pos, out var len) || len > (ulong)(buf.Length - pos)) return false;
                pos += (int)len;
                return true;
            case 5:
                pos += 4;
                return pos <= buf.Length;
            default:
                return false;
        }
    }

    private static void ParseQueryStatsResponse(ReadOnlySpan<byte> message, Dictionary<string, long> result)
    {
        var pos = 0;
        while (pos < message.Length)
        {
            if (!TryReadVarint(message, ref pos, out var key)) break;
            var field = (int)(key >> 3);
            var wireType = (int)(key & 7);
            if (field == 1 && wireType == 2)
            {
                if (!TryReadVarint(message, ref pos, out var len) || len > (ulong)(message.Length - pos)) break;
                ParseStat(message.Slice(pos, (int)len), result);
                pos += (int)len;
            }
            else
            {
                if (!SkipField(message, ref pos, wireType)) break;
            }
        }
    }

    private static void ParseStat(ReadOnlySpan<byte> message, Dictionary<string, long> result)
    {
        string? name = null;
        long value = 0;
        var pos = 0;
        while (pos < message.Length)
        {
            if (!TryReadVarint(message, ref pos, out var key)) break;
            var field = (int)(key >> 3);
            var wireType = (int)(key & 7);
            if (field == 1 && wireType == 2)
            {
                if (!TryReadVarint(message, ref pos, out var len) || len > (ulong)(message.Length - pos)) break;
                name = Encoding.UTF8.GetString(message.Slice(pos, (int)len));
                pos += (int)len;
            }
            else if (field == 2 && wireType == 0)
            {
                if (!TryReadVarint(message, ref pos, out var raw)) break;
                value = unchecked((long)raw);
            }
            else
            {
                if (!SkipField(message, ref pos, wireType)) break;
            }
        }
        if (!string.IsNullOrEmpty(name)) result[name] = value;
    }

    public void Dispose()
    {
        _http.Dispose();
    }
}
