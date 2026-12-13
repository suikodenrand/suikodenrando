using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SuikodenRandomizer.AvatarPlugin;

// UAT v0 (https://github.com/black-sliver/UAT/blob/master/PROTOCOL.md).
// Publish runs on the game thread. Only immutable copies of the public tracker
// variables cross to the socket workers. No game references or remote actions.
internal sealed class ToranUatServer : IDisposable
{
    private const int Limit = 8192;
    private const int MaxClients = 4;
    private static readonly byte[] Greeting = Encoding.UTF8.GetBytes(
        "[{\"cmd\":\"Info\",\"protocol\":0,\"name\":\"Stars of Destiny\",\"features\":[],\"slots\":[]}]");

    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TcpListener? _listener;
    private volatile string? _error;
    private int _disposed, _greetings, _syncs;
    private Dictionary<string, object> _values = new(StringComparer.Ordinal);
    private TaskCompletionSource<bool> _changed = Signal();

    internal int Port { get; }
    internal int Greetings => Volatile.Read(ref _greetings);
    internal int Syncs => Volatile.Read(ref _syncs);
    internal string? Error => _error;
    internal Task Completion { get; } = Task.CompletedTask;

    internal ToranUatServer(int port = 65399)
    {
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
            _listener.Start(MaxClients);
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            Completion = Task.Run(Accept);
        }
        catch (Exception e) when (e is SocketException or ArgumentException or NotSupportedException)
        {
            _error = e.Message;
            _listener?.Stop();
        }
    }

    private static TaskCompletionSource<bool> Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void Publish(IReadOnlyDictionary<string, object> values)
    {
        if (_error is not null || Volatile.Read(ref _disposed) != 0) return;
        lock (_gate)
        {
            var same = values.Count == _values.Count;
            foreach (var pair in values)
            {
                if (pair.Value is not (string or int or bool))
                    throw new ArgumentException("Tracker variables must be strings, integers or booleans.", nameof(values));
                if (!_values.TryGetValue(pair.Key, out var old) || !Equals(old, pair.Value)) same = false;
            }
            if (same) return;
            _values = new Dictionary<string, object>(values, StringComparer.Ordinal);
            _changed.TrySetResult(true);
            _changed = Signal();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener?.Stop();
        _ = Completion.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
    }

    private async Task Accept()
    {
        var clients = new HashSet<Task>();
        var token = _stop.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client = await _listener!.AcceptTcpClientAsync(token);
                clients.RemoveWhere(task => task.IsCompleted);
                if (clients.Count >= MaxClients) client.Dispose();
                else clients.Add(Task.Run(() => Serve(client, token)));
            }
        }
        catch (Exception e)
        {
            if (!token.IsCancellationRequested) _error = e.Message;
        }
        finally
        {
            if (!token.IsCancellationRequested) _stop.Cancel();
            _listener!.Stop();
            await Task.WhenAll(clients);
        }
    }

    private async Task Serve(TcpClient client, CancellationToken stop)
    {
        using (client)
        using (var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var token = lifetime.Token;
                lifetime.CancelAfter(TimeSpan.FromSeconds(5));
                if (!await Upgrade(stream, token)) return;
                using var ws = WebSocket.CreateFromStream(stream, true, null, TimeSpan.FromSeconds(20));
                await ws.SendAsync(Greeting.AsMemory(), WebSocketMessageType.Text, true, token);
                Interlocked.Increment(ref _greetings);

                // PopTracker answers Info with Sync for the empty slot. Every new
                // connection and explicit resync starts from the entire snapshot.
                Dictionary<string, object>? sent = null;
                var buffer = new byte[Limit];
                Task<int> incoming = Receive(ws, buffer, token);
                while (!token.IsCancellationRequested)
                {
                    Dictionary<string, object> current;
                    Task changed;
                    lock (_gate) { current = _values; changed = _changed.Task; }

                    bool received = incoming.IsCompleted;
                    int size = received ? await incoming : 0;
                    if (size < 0)
                    {
                        lifetime.CancelAfter(TimeSpan.FromSeconds(2));
                        await ws.CloseOutputAsync((WebSocketCloseStatus)(-size), "", token);
                        return;
                    }

                    var reply = new List<object>();
                    bool sync = false;
                    if (received)
                    {
                        try { sync = Parse(buffer.AsMemory(0, size), reply); }
                        catch (JsonException)
                        {
                            lifetime.CancelAfter(TimeSpan.FromSeconds(2));
                            await ws.CloseOutputAsync(WebSocketCloseStatus.InvalidPayloadData, "", token);
                            return;
                        }
                    }

                    if (sync || (sent is not null && !ReferenceEquals(sent, current)))
                    {
                        foreach (var pair in current)
                            if (sync || !sent!.TryGetValue(pair.Key, out var old) || !Equals(old, pair.Value))
                                reply.Add(new { cmd = "Var", name = pair.Key, value = pair.Value });
                        // PopTracker retains old values. Remove stale markers when
                        // a different campaign sends a smaller collection.
                        if (sent is not null)
                            foreach (var pair in sent)
                                if (!current.ContainsKey(pair.Key))
                                {
                                    object zero = pair.Value switch { bool => false, string => "", _ => 0 };
                                    reply.Add(new { cmd = "Var", name = pair.Key, value = zero });
                                }
                        sent = current;
                    }
                    if (sync || reply.Count != 0)
                    {
                        if (sent is not null) lifetime.CancelAfter(TimeSpan.FromSeconds(5));
                        await ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(reply).AsMemory(), WebSocketMessageType.Text, true, token);
                        if (sync) Interlocked.Increment(ref _syncs);
                        if (sent is not null) lifetime.CancelAfter(Timeout.Infinite);
                    }
                    if (received) incoming = Receive(ws, buffer, token);
                    await Task.WhenAny(incoming, changed);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException
                or WebSocketException or ObjectDisposedException or InvalidOperationException)
            {
                // An invalid or closing peer must not disable other trackers.
            }
        }
    }

    private static async Task<int> Receive(WebSocket ws, byte[] buffer, CancellationToken token)
    {
        int used = 0;
        while (used < buffer.Length)
        {
            var result = await ws.ReceiveAsync(buffer.AsMemory(used), token);
            if (result.MessageType == WebSocketMessageType.Close) return -(int)WebSocketCloseStatus.NormalClosure;
            if (result.MessageType != WebSocketMessageType.Text) return -(int)WebSocketCloseStatus.InvalidMessageType;
            used += result.Count;
            if (result.EndOfMessage) return used;
        }
        return -(int)WebSocketCloseStatus.MessageTooBig;
    }

    private static bool Parse(ReadOnlyMemory<byte> packet, List<object> errors)
    {
        using var doc = JsonDocument.Parse(packet, new JsonDocumentOptions { MaxDepth = 8 });
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new { cmd = "ErrorReply", name = "", argument = "cmd", reason = "bad value" });
            return false;
        }
        bool sync = false;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("cmd", out var cmd))
                errors.Add(new { cmd = "ErrorReply", name = "", argument = "cmd", reason = "missing argument" });
            else if (cmd.ValueKind != JsonValueKind.String)
                errors.Add(new { cmd = "ErrorReply", name = "", argument = "cmd", reason = "bad value" });
            else if (cmd.GetString() != "Sync")
                errors.Add(new { cmd = "ErrorReply", name = cmd.GetString(), reason = "unknown cmd" });
            else if (item.TryGetProperty("slot", out var slot) && (slot.ValueKind != JsonValueKind.String || slot.GetString() != ""))
                errors.Add(new { cmd = "ErrorReply", name = "Sync", argument = "slot", reason = "bad value" });
            else sync = true;
        }
        return sync;
    }

    // A private loopback listener avoids HTTP.sys URL reservations on Windows.
    // Reject browsers and DNS rebinding before sending any tracker information.
    private async Task<bool> Upgrade(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[Limit];
        int used = 0;
        while (used < buffer.Length)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(used), token);
            if (count == 0) return false;
            used += count;
            if (used >= 4 && buffer[used - 4] == 13 && buffer[used - 3] == 10 && buffer[used - 2] == 13 && buffer[used - 1] == 10)
                break;
        }
        var lines = Encoding.ASCII.GetString(buffer, 0, used).Split("\r\n");
        if (used == Limit || lines[0] != "GET / HTTP/1.1") return false;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length - 2; i++)
        {
            int split = lines[i].IndexOf(':');
            if (split < 1 || !headers.TryAdd(lines[i][..split].Trim(), lines[i][(split + 1)..].Trim())) return false;
        }
        if (!headers.TryGetValue("Host", out var host) ||
            (host != $"127.0.0.1:{Port}" && !host.Equals($"localhost:{Port}", StringComparison.OrdinalIgnoreCase)) ||
            headers.ContainsKey("Origin") || headers.ContainsKey("Sec-WebSocket-Origin") ||
            !headers.TryGetValue("Upgrade", out var upgrade) || !upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase) ||
            !headers.TryGetValue("Connection", out var connection) ||
            !Array.Exists(connection.Split(','), value => value.Trim().Equals("Upgrade", StringComparison.OrdinalIgnoreCase)) ||
            headers.GetValueOrDefault("Sec-WebSocket-Version") != "13" ||
            !headers.TryGetValue("Sec-WebSocket-Key", out var key) || key.Length != 24 ||
            !Convert.TryFromBase64String(key, new byte[16], out int bytes) || bytes != 16) return false;

        // RFC 6455 section 4.2.2 mandates SHA-1 for this public handshake nonce.
        string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        string response = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
            "Sec-WebSocket-Accept: " + accept + "\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response).AsMemory(), token);
        return true;
    }
}
