using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ma2ApcMini.Core.Demo;

/// <summary>
/// A tiny stand-in for the grandMA2 web remote on 127.0.0.1, for trying the app
/// without a desk (--demo). It speaks the login/playbacks protocol, has a few
/// programmed executors with appearance colors per page, and toggles executors
/// when their buttons are pressed.
/// </summary>
public sealed class DemoDesk : IAsyncDisposable
{
    private static readonly string[] Colors = ["#FF0000", "#00FF00", "#0055FF", "#FFFF00", "#FF00FF", "#00FFFF", "#FF7F00", "#FFFFFF"];

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly HashSet<(int Page, int Exec)> _running = [];
    private readonly Dictionary<(int Page, int Exec), double> _faders = new();
    private int _nextSession = 1;
    private Task? _accept;

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start()
    {
        _listener.Start();
        _accept = Task.Run(AcceptLoopAsync);
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        if (_accept is not null)
        {
            try { await _accept.ConfigureAwait(false); } catch { /* stopping */ }
        }
        _stop.Dispose();
    }

    /// <summary>Executor appearance on the demo desk (null = empty).</summary>
    internal static string? Appearance(int page, int exec)
    {
        var slot = exec % 100;
        var seed = (slot * 7 + page * 13) % 17;
        if (seed is 3 or 8 or 12) return null; // empty
        if (seed % 4 == 0) return "#FFFF80";   // programmed, no appearance
        return Colors[(slot + page) % Colors.Length];
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false); }
            catch { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            var stream = client.GetStream();
            if (!await HandshakeAsync(stream).ConfigureAwait(false)) return;
            using var ws = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true });
            int session;
            lock (_gate) session = _nextSession++;
            await SendAsync(ws, """{"status":"server ready","appType":"gma2"}""").ConfigureAwait(false);
            var buffer = new byte[16 * 1024];
            var message = new MemoryStream();
            while (ws.State == WebSocketState.Open && !_stop.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buffer, _stop.Token).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(message.ToArray());
                message.SetLength(0);
                foreach (var reply in Respond(text, session)) await SendAsync(ws, reply).ConfigureAwait(false);
            }
        }
        catch
        {
            // client went away
        }
    }

    private IEnumerable<string> Respond(string text, int session)
    {
        var msg = JsonNode.Parse(text) as JsonObject;
        if (msg is null) yield break;
        var type = (string?)msg["requestType"];
        if (type is null && msg["session"] is { } s && (int)s == 0)
        {
            yield return $$"""{"forceLogin":true,"session":{{session}}}""";
        }
        else if (type is null && msg["session"] is not null)
        {
            yield return $$"""{"session":{{session}}}""";
        }
        else if (type == "login")
        {
            yield return $$"""{"responseType":"login","result":true,"session":{{session}}}""";
        }
        else if (type == "playbacks")
        {
            yield return Playbacks(msg, session);
        }
        else if (type == "playbacks_userInput")
        {
            UserInput(msg);
        }
    }

    private void UserInput(JsonObject msg)
    {
        var exec = (int?)msg["execIndex"] ?? -1;
        var page = (int?)msg["pageIndex"] ?? 0;
        lock (_gate)
        {
            if (msg["faderValue"] is { } fv)
            {
                var value = (double)fv;
                _faders[(page, exec)] = value;
                if (value > 0.001) _running.Add((page, exec)); else _running.Remove((page, exec));
            }
            else if ((bool?)msg["pressed"] == true && Appearance(page, exec) is not null)
            {
                if (!_running.Remove((page, exec))) _running.Add((page, exec));
            }
        }
    }

    private string Playbacks(JsonObject msg, int session)
    {
        var start = (int?)msg["startIndex"]?[0] ?? 0;
        var count = (int?)msg["itemsCount"]?[0] ?? 0;
        var page = (int?)msg["pageIndex"] ?? 0;
        var itemsType = (int?)msg["itemsType"]?[0] ?? 3;
        var blocks = new JsonArray();
        lock (_gate)
        {
            for (var b = start; b < start + count; b += 5)
            {
                var block = new JsonArray();
                for (var exec = b; exec < b + 5; exec++)
                {
                    var color = Appearance(page, exec);
                    block.Add(new JsonObject
                    {
                        ["iExec"] = exec,
                        ["combinedItems"] = 1,
                        ["isRun"] = _running.Contains((page, exec)) ? 1 : 0,
                        ["bdC"] = color ?? "#3D3D3D",
                        ["i"] = new JsonObject { ["c"] = color is null ? "#000000" : "#FFFFFF" },
                    });
                }
                blocks.Add(block);
            }
        }
        var response = new JsonObject
        {
            ["responseType"] = "playbacks",
            ["responseSubType"] = itemsType,
            ["iPage"] = page,
            ["itemGroups"] = new JsonArray(new JsonObject { ["items"] = blocks }),
            ["session"] = session,
        };
        return response.ToJsonString();
    }

    private static Task SendAsync(WebSocket ws, string text) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None);

    private static async Task<bool> HandshakeAsync(NetworkStream stream)
    {
        var request = new StringBuilder();
        var buffer = new byte[1];
        while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(buffer).ConfigureAwait(false) == 0 || request.Length > 8192) return false;
            request.Append((char)buffer[0]);
        }
        var key = request.ToString().Split("\r\n")
            .Select(l => l.Split(':', 2))
            .FirstOrDefault(p => p.Length == 2 && p[0].Trim().Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))?[1].Trim();
        if (key is null) return false;
        var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
        var response = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                       $"Sec-WebSocket-Accept: {accept}\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response)).ConfigureAwait(false);
        return true;
    }
}
