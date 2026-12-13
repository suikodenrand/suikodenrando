using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuikodenRandomizer.AvatarPlugin;

internal static class Program
{
    private const string Sync = "[{\"cmd\":\"Sync\",\"slot\":\"\"}]";
    private static void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException("UAT failure: " + label);
    }

    private static Task Send(ClientWebSocket ws, string json, CancellationToken token, bool final = true) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(json).AsMemory(), WebSocketMessageType.Text, final, token).AsTask();

    private static async Task<JsonElement[]> Read(ClientWebSocket ws, CancellationToken token)
    {
        using var data = new MemoryStream();
        var bytes = new byte[47];
        while (true)
        {
            var part = await ws.ReceiveAsync(bytes.AsMemory(), token);
            Require(part.MessageType == WebSocketMessageType.Text, "text packet");
            data.Write(bytes, 0, part.Count);
            if (part.EndOfMessage) break;
        }
        return JsonSerializer.Deserialize<JsonElement[]>(data.ToArray())!;
    }

    private static async Task<Dictionary<string, JsonElement>> Vars(ClientWebSocket ws, CancellationToken token)
    {
        var items = await Read(ws, token);
        Require(items.All(e => e.GetProperty("cmd").GetString() == "Var"), "all commands are variables");
        return items.ToDictionary(e => e.GetProperty("name").GetString()!, e => e.GetProperty("value"));
    }

    private static async Task<ClientWebSocket> Connect(Uri url, CancellationToken token)
    {
        var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        await ws.ConnectAsync(url, token);
        var info = (await Read(ws, token)).Single();
        Require(info.GetProperty("cmd").GetString() == "Info" && info.GetProperty("protocol").GetInt32() == 0 &&
            info.GetProperty("slots").GetArrayLength() == 0, "v0 greeting first, no slot selection");
        return ws;
    }

    private static async Task Rejected(Uri url, string header, string value, CancellationToken token)
    {
        using var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        ws.Options.SetRequestHeader(header, value);
        try { await ws.ConnectAsync(url, token); }
        catch (WebSocketException) { return; }
        throw new InvalidOperationException("Unexpected upgrade for " + header);
    }

    private static async Task Exercise(Uri url, ToranUatServer host, CancellationToken token)
    {
        var values = new Dictionary<string, object> { ["active"] = true, ["keys"] = 4, ["place"] = "Teien \"Dock\"\n\u2605" };
        host.Publish(values);
        values["keys"] = 99;
        using var play = await Connect(url, token);
        await Send(play, Sync[..10], token, false);
        await Send(play, Sync[10..], token);
        var state = await Vars(play, token);
        Require(state.Count == 3 && state["keys"].GetInt32() == 4 && state["active"].GetBoolean() &&
            state["place"].GetString() == (string)values["place"], "immutable snapshot, escaped text and fragmented Sync");

        await Send(play, "[{\"cmd\":\"Change\"},{\"cmd\":\"Sync\",\"slot\":\"other\"},{\"cmd\":\"Sync\",\"unused\":1}]", token);
        var reply = await Read(play, token);
        Require(reply.Length == 5 && reply[0].GetProperty("cmd").GetString() == "ErrorReply" &&
            reply[0].GetProperty("reason").GetString() == "unknown cmd" &&
            reply[1].GetProperty("argument").GetString() == "slot" &&
            reply.Skip(2).All(x => x.GetProperty("cmd").GetString() == "Var"), "batch errors plus explicit resync");

        using var stream = await Connect(new Uri($"ws://localhost:{host.Port}/"), token);
        await Send(stream, Sync, token);
        Require((await Vars(stream, token)).Count == 3, "independent second tracker");
        values["keys"] = 4;
        host.Publish(values);
        values["keys"] = 5;
        host.Publish(values);
        foreach (var ws in new[] { play, stream })
        {
            var delta = await Vars(ws, token);
            Require(delta.Count == 1 && delta["keys"].GetInt32() == 5, "only changed variables");
        }
        host.Publish(new Dictionary<string, object> { ["keys"] = 0 });
        var rewind = await Vars(play, token);
        Require(rewind["keys"].GetInt32() == 0 && !rewind["active"].GetBoolean() && rewind["place"].GetString() == "",
            "load earlier save and remove absent values");
        await stream.CloseAsync(WebSocketCloseStatus.NormalClosure, "", token);
        await Send(play, "not JSON", token);
        var close = await play.ReceiveAsync(new byte[20].AsMemory(), token);
        Require(close.MessageType == WebSocketMessageType.Close && play.CloseStatus == WebSocketCloseStatus.InvalidPayloadData,
            "malformed packet closes only offending peer");

        using var again = await Connect(url, token);
        await Send(again, Sync, token);
        var fresh = await Vars(again, token);
        Require(fresh.Count == 1 && fresh["keys"].GetInt32() == 0, "reconnect receives current full state");
        await Send(again, new string(' ', 8193), token);
        close = await again.ReceiveAsync(new byte[20].AsMemory(), token);
        Require(close.MessageType == WebSocketMessageType.Close && again.CloseStatus == WebSocketCloseStatus.MessageTooBig,
            "oversized packet rejected");
    }

    private static async Task Main()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        using var host = new ToranUatServer(0);
        Require(host.Error is null && host.Port > 0, "loopback bind");
        using (var collision = new ToranUatServer(host.Port))
            Require(collision.Error is not null && collision.Port == 0, "port conflict isolated");
        var url = new Uri($"ws://127.0.0.1:{host.Port}/");
        await Rejected(url, "Origin", "https://example.org", token);
        await Rejected(url, "Host", "example.org", token);
        await Exercise(url, host, token);
        using var halfOpen = new TcpClient();
        await halfOpen.ConnectAsync("127.0.0.1", host.Port, token);
        using var idle = await Connect(url, token);
        host.Dispose();
        await host.Completion.WaitAsync(token);
        Require(host.Error is null, "shutdown with clients and pending handshakes");
        Console.WriteLine("UAT v0 passed real loopback WebSockets, batched Sync, deltas, save rollback, reconnect, limits, origin and host checks, port collision and shutdown.");
    }
}
