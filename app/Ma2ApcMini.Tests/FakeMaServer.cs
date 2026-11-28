using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ma2ApcMini.Tests;

internal enum MaMode
{
    Normal,
    /// <summary>Every message is answered with session -1 (remote login disabled).</summary>
    RemoteOff,
    /// <summary>Sends connections_limit_reached right after connect.</summary>
    Limit,
    BadLogin,
    /// <summary>Echoes pings but never answers playbacks requests.</summary>
    Stale,
}

internal sealed record Keyed(int Session, int CurrentSession);

/// <summary>In-process fake grandMA2 web remote (Kestrel + WebSockets on 127.0.0.1).</summary>
internal sealed class FakeMaServer : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly List<WebSocket> _sockets = [];
    private WebApplication? _app;
    private int _sessions;

    public volatile MaMode Mode = MaMode.Normal;
    /// <summary>After the login reply, send {"session":0} (desk dropped our session).</summary>
    public volatile bool DropSessionAfterLogin;
    /// <summary>Send an unparsable frame right after "server ready".</summary>
    public volatile bool SendGarbage;

    public int Port { get; private set; }
    public string Url => $"ws://127.0.0.1:{Port}/?ma=1";
    public int Connections;
    public int Logins;
    public int SessionsIssued => _sessions;
    public readonly ConcurrentQueue<string> Received = new();
    public readonly ConcurrentQueue<Keyed> Keys = new();
    public readonly ConcurrentQueue<(int StartIndex, int Type, int Session, int Current)> PlaybackRequests = new();
    public int Closes;
    public int Pings;

    public IEnumerable<JsonElement> ReceivedJson => Received.Select(m => JsonDocument.Parse(m).RootElement.Clone());

    public async Task StartAsync(int port = 0)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = ["--hostBuilder:reloadConfigOnChange=false"] });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        var app = builder.Build();
        app.UseWebSockets();
        app.Map("/", async ctx =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await ServeAsync(ws);
        });
        await app.StartAsync();
        _app = app;
        Port = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;
    }

    /// <summary>Abort all client connections but keep listening (desk dropped us).</summary>
    public void DropAll()
    {
        List<WebSocket> sockets;
        lock (_gate) sockets = [.. _sockets];
        foreach (var s in sockets) { try { s.Abort(); } catch { /* already gone */ } }
    }

    public async Task StopAsync()
    {
        List<WebSocket> sockets;
        lock (_gate) { sockets = [.. _sockets]; _sockets.Clear(); }
        foreach (var s in sockets) { try { s.Abort(); } catch { /* already gone */ } }
        var app = _app;
        _app = null;
        if (app is null) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await app.StopAsync(cts.Token); } catch (OperationCanceledException) { }
        await app.DisposeAsync();
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    private async Task ServeAsync(WebSocket ws)
    {
        lock (_gate) _sockets.Add(ws);
        Interlocked.Increment(ref Connections);
        var sess = 0;
        try
        {
            if (Mode == MaMode.Limit)
            {
                await SendAsync(ws, "{\"responseType\":\"connections_limit_reached\"}");
                await ReadLoop(ws, _ => Task.CompletedTask);
                return;
            }
            await SendAsync(ws, "{\"status\":\"server ready\"}");
            if (SendGarbage) await SendAsync(ws, "this is {not json");
            await ReadLoop(ws, async text =>
            {
                Received.Enqueue(text);
                var o = JsonDocument.Parse(text).RootElement;
                if (Mode == MaMode.RemoteOff) { await SendAsync(ws, "{\"session\":-1}"); return; }
                var type = o.TryGetProperty("requestType", out var rt) ? rt.GetString() : null;
                switch (type)
                {
                    case "login":
                        Interlocked.Increment(ref Logins);
                        await SendAsync(ws, $"{{\"responseType\":\"login\",\"result\":{(Mode == MaMode.BadLogin ? "false" : "true")},\"session\":{sess}}}");
                        if (DropSessionAfterLogin) await SendAsync(ws, "{\"session\":0}");
                        return;
                    case "playbacks":
                        var start = o.GetProperty("startIndex")[0].GetInt32();
                        var itemsType = o.GetProperty("itemsType")[0].GetInt32();
                        PlaybackRequests.Enqueue((start, itemsType, o.GetProperty("session").GetInt32(), sess));
                        if (Mode == MaMode.Stale) return;
                        await SendAsync(ws, PlaybacksResponse(o));
                        return;
                    case "playbacks_userInput":
                        Keys.Enqueue(new Keyed(o.GetProperty("session").GetInt32(), sess));
                        return;
                    case "close":
                        Interlocked.Increment(ref Closes);
                        return;
                    case not null:
                        return;
                }
                var session = o.TryGetProperty("session", out var sv) ? sv.GetInt32() : -99;
                if (session == 0)
                {
                    sess = Interlocked.Increment(ref _sessions);
                    await SendAsync(ws, $"{{\"forceLogin\":true,\"session\":{sess}}}");
                    return;
                }
                Interlocked.Increment(ref Pings);
                await SendAsync(ws, $"{{\"session\":{session}}}");
            });
        }
        catch (Exception e) { if (Environment.GetEnvironmentVariable("FAKE_MA_DEBUG") == "1") Console.Error.WriteLine("fake MA: " + e); }
        finally
        {
            lock (_gate) _sockets.Remove(ws);
        }
    }

    public static string PlaybacksResponse(JsonElement request)
    {
        var start = request.GetProperty("startIndex")[0].GetInt32();
        var count = request.GetProperty("itemsCount")[0].GetInt32();
        var type = request.GetProperty("itemsType")[0].GetInt32();
        var blocks = new List<string>();
        for (var b = 0; b * 5 < count; b++)
        {
            var items = Enumerable.Range(0, Math.Min(5, count - b * 5)).Select(i =>
                $"{{\"iExec\":{start + b * 5 + i},\"bdC\":\"#FFFF80\",\"isRun\":0,\"combinedItems\":1}}");
            blocks.Add("[" + string.Join(",", items) + "]");
        }
        return $"{{\"responseType\":\"playbacks\",\"responseSubType\":{type},\"itemGroups\":[{{\"items\":[{string.Join(",", blocks)}]}}]}}";
    }

    private static async Task ReadLoop(WebSocket ws, Func<string, Task> onText)
    {
        var buffer = new byte[16 * 1024];
        while (ws.State == WebSocketState.Open)
        {
            var sb = new StringBuilder();
            WebSocketReceiveResult r;
            do
            {
                r = await ws.ReceiveAsync(buffer, CancellationToken.None);
                if (r.MessageType == WebSocketMessageType.Close) return;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, r.Count));
            } while (!r.EndOfMessage);
            await onText(sb.ToString());
        }
    }

    private static async Task SendAsync(WebSocket ws, string text)
    {
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None); }
        catch (Exception) { /* peer gone */ }
    }
}
