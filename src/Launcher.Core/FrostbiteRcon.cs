using System.Buffers.Binary;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Launcher.Core;

public sealed class RconException : Exception
{
    public RconException(string message) : base(message) { }
}

/// <summary>Клиент Frostbite RCON (BF3, BF4, BFH): login.hashed + текстовые команды.</summary>
public sealed class FrostbiteRcon : IDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private uint _seq;

    private FrostbiteRcon(TcpClient client)
    {
        _client = client;
        _stream = client.GetStream();
    }

    public static bool IsSupported(ServiceDefinition def) =>
        def.GameKey is "bf3" or "bf4" or "bfh" && def.RconPort > 0 && !string.IsNullOrEmpty(def.RconPassword);

    public static async Task<FrostbiteRcon> ConnectAsync(string host, int port, string password, int timeoutMs = 4000)
    {
        if (port <= 0) throw new RconException("RCON port is not configured");
        var client = new TcpClient();
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            client.Dispose();
            throw new RconException(ex is OperationCanceledException ? "connect timeout" : ex.Message);
        }

        var rcon = new FrostbiteRcon(client) { _seq = 0 };
        try
        {
            await rcon.AuthenticateAsync(password, timeoutMs).ConfigureAwait(false);
            return rcon;
        }
        catch
        {
            rcon.Dispose();
            throw;
        }
    }

    private async Task AuthenticateAsync(string password, int timeoutMs)
    {
        var first = await SendAsync(new[] { "login.hashed" }, timeoutMs).ConfigureAwait(false);
        if (first.Length < 2 || !string.Equals(first[0], "OK", StringComparison.OrdinalIgnoreCase))
            throw new RconException("login.hashed: " + string.Join(" ", first));
        var saltHex = first[1].Trim();
        byte[] salt;
        try
        {
            salt = Convert.FromHexString(saltHex);
        }
        catch
        {
            throw new RconException("invalid salt");
        }
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        var combined = new byte[salt.Length + passwordBytes.Length];
        Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
        Buffer.BlockCopy(passwordBytes, 0, combined, salt.Length, passwordBytes.Length);
        var hash = Convert.ToHexString(MD5.HashData(combined));
        var second = await SendAsync(new[] { "login.hashed", hash }, timeoutMs).ConfigureAwait(false);
        if (second.Length == 0 || !string.Equals(second[0], "OK", StringComparison.OrdinalIgnoreCase))
            throw new RconException("auth failed: " + string.Join(" ", second));
    }

    public async Task<string[]> SendCommandAsync(string command, int timeoutMs = 5000)
    {
        var words = command.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return Array.Empty<string>();
        return await SendAsync(words, timeoutMs).ConfigureAwait(false);
    }

    public Task<string[]> SendWordsAsync(IReadOnlyList<string> words, int timeoutMs = 5000)
    {
        if (words.Count == 0) return Task.FromResult(Array.Empty<string>());
        return SendAsync(words, timeoutMs);
    }

    private async Task<string[]> SendAsync(IReadOnlyList<string> words, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        await WritePacketAsync(words, cts.Token).ConfigureAwait(false);
        return await ReadPacketAsync(cts.Token).ConfigureAwait(false);
    }

    private async Task WritePacketAsync(IReadOnlyList<string> words, CancellationToken token)
    {
        var body = new MemoryStream();
        var buf = new byte[4];
        foreach (var word in words)
        {
            var bytes = Encoding.UTF8.GetBytes(word);
            BinaryPrimitives.WriteUInt32LittleEndian(buf, (uint)bytes.Length);
            body.Write(buf, 0, 4);
            body.Write(bytes, 0, bytes.Length);
            body.WriteByte(0);
        }
        var bodyBytes = body.ToArray();
        var header = new byte[12];
        var seq = (_seq++) & 0x3FFFFFFF;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0, 4), seq);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4, 4), (uint)(bodyBytes.Length + 12));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8, 4), (uint)words.Count);
        await _stream.WriteAsync(header, token).ConfigureAwait(false);
        await _stream.WriteAsync(bodyBytes, token).ConfigureAwait(false);
        await _stream.FlushAsync(token).ConfigureAwait(false);
    }

    private async Task<string[]> ReadPacketAsync(CancellationToken token)
    {
        var header = new byte[12];
        await _stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4));
        var wordCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));
        if (size < 12 || size > 4 * 1024 * 1024 || wordCount > 4096) throw new RconException("bad packet");
        var bodyLength = (int)size - 12;
        var body = bodyLength > 0 ? new byte[bodyLength] : Array.Empty<byte>();
        if (bodyLength > 0) await _stream.ReadExactlyAsync(body, token).ConfigureAwait(false);

        var words = new List<string>((int)Math.Min(wordCount, 64));
        var off = 0;
        while (off + 4 <= body.Length && words.Count < wordCount)
        {
            var len = (int)BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(off, 4));
            off += 4;
            if (len < 0 || off + len > body.Length) break;
            words.Add(Encoding.UTF8.GetString(body, off, len));
            off += len + 1;
        }
        return words.ToArray();
    }

    public void Dispose()
    {
        try { _stream.Dispose(); } catch { }
        try { _client.Dispose(); } catch { }
    }

    public static async Task<OperationResult> QueryAsync(ServiceDefinition def, string command, string language, int timeoutMs = 5000)
    {
        string T(string key, params object[] args) => args.Length == 0 ? Localization.T(language, key) : Localization.F(language, key, args);
        if (!IsSupported(def)) return OperationResult.Failure(T("rcon.err_not_supported"));
        try
        {
            using var rcon = await ConnectAsync(def.RconHost, def.RconPort, def.RconPassword, 4000).ConfigureAwait(false);
            var words = await rcon.SendCommandAsync(command, timeoutMs).ConfigureAwait(false);
            return OperationResult.Success(words.Length == 0 ? "" : string.Join(" ", words));
        }
        catch (Exception ex)
        {
            return OperationResult.Failure(T("rcon.err_failed", ex.Message));
        }
    }

    public static async Task<bool> TryQuitAsync(string host, int port, string password, int timeoutMs = 2500)
    {
        try
        {
            using var rcon = await ConnectAsync(host, port, password, timeoutMs).ConfigureAwait(false);
            using var cts = new CancellationTokenSource(timeoutMs);
            await rcon.WritePacketAsync(new[] { "admin.shutDown" }, cts.Token).ConfigureAwait(false);
            try
            {
                await rcon.ReadPacketAsync(cts.Token).ConfigureAwait(false);
            }
            catch
            {
                // сервер может закрыть соединение до ответа — команда уже отправлена
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
