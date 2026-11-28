using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Ma2ApcMini.Core.Ma2;

namespace Ma2ApcMini.Tests;

public class Ma2ClientTests
{
    private sealed class Harness(FakeMaServer server, Func<string>? url = null, Ma2Timings? timings = null) : IAsyncDisposable
    {
        public readonly List<string> Log = [];
        public readonly List<MaState> States = [];
        public readonly List<int> PlaybackSubTypes = [];
        public readonly Ma2Client Client = new(
            () => new Ma2Endpoint(url?.Invoke() ?? server.Url, "apcmini", "remote"),
            s => [Ma2Requests.Playbacks(100, 10, 0, 3, s), Ma2Requests.Playbacks(0, 10, 0, 2, s)],
            timings ?? T.Fast);

        public Harness Start()
        {
            Client.Log += m => { lock (Log) Log.Add(m); };
            Client.StateChanged += s => { lock (States) States.Add(s); };
            Client.Playbacks += (t, _) => { lock (PlaybackSubTypes) PlaybackSubTypes.Add(t); };
            Client.Start();
            return this;
        }

        public bool Logged(string fragment) { lock (Log) return Log.Any(l => l.Contains(fragment)); }
        public int LogCount(string fragment) { lock (Log) return Log.Count(l => l.Contains(fragment)); }
        public async Task Online() => await Wait.AssertAsync(() => Client.State == MaState.Online, "client online", 8000);
        public ValueTask DisposeAsync() => Client.DisposeAsync();
    }

    private static async Task<FakeMaServer> Server(Action<FakeMaServer>? configure = null)
    {
        var s = new FakeMaServer();
        configure?.Invoke(s);
        await s.StartAsync();
        return s;
    }

    [Fact(Skip = Bug.Poll)]
    public async Task NormalLoginGoesOnlineAndPollsWithTheRightSession()
    {
        await using var srv = await Server();
        await using var h = new Harness(srv).Start();
        await h.Online();
        Assert.Equal(1, srv.SessionsIssued);
        Assert.Equal(1, h.Client.Session);
        await Wait.AssertAsync(() => srv.PlaybackRequests.Count >= 4 && h.PlaybackSubTypes.Count >= 2, "polls");
        Assert.All(srv.PlaybackRequests, p => Assert.Equal(p.Current, p.Session));
        Assert.Contains(srv.PlaybackRequests, p => p.Type == 3 && p.StartIndex == 100);
        Assert.Contains(srv.PlaybackRequests, p => p.Type == 2 && p.StartIndex == 0);
        lock (h.PlaybackSubTypes) { Assert.Contains(3, h.PlaybackSubTypes); Assert.Contains(2, h.PlaybackSubTypes); }
        Assert.True(h.Client.LastPlaybacksAt > DateTimeOffset.UtcNow.AddSeconds(-5));
        await Wait.AssertAsync(() => srv.Pings > 0, "heartbeat pings with session");
        Assert.True(h.Logged("angemeldet"));
        lock (h.States) Assert.Equal([MaState.Connecting, MaState.LoggingIn, MaState.Online], h.States);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task SessionMinusOneDoesNotCrashAndKeepsRetrying()
    {
        await using var srv = await Server(s => s.Mode = MaMode.RemoteOff);
        await using var h = new Harness(srv).Start();
        await Wait.AssertAsync(() => srv.Connections >= 2, "second connection attempt");
        Assert.NotEqual(MaState.Online, h.Client.State);
        Assert.True(h.Logged("Remote-Login ist aus"));
        // recovers once the desk allows remote login again
        srv.Mode = MaMode.Normal;
        await h.Online();
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ConnectionLimitRetries()
    {
        await using var srv = await Server(s => s.Mode = MaMode.Limit);
        await using var h = new Harness(srv).Start();
        await Wait.AssertAsync(() => srv.Connections >= 2, "retry after limit");
        Assert.True(h.Logged("Verbindungslimit"));
        Assert.NotEqual(MaState.Online, h.Client.State);
        srv.Mode = MaMode.Normal;
        await h.Online();
    }

    [Fact(Skip = Bug.Poll)]
    public async Task RejectedLoginRetries()
    {
        await using var srv = await Server(s => s.Mode = MaMode.BadLogin);
        await using var h = new Harness(srv).Start();
        await Wait.AssertAsync(() => srv.Logins >= 2, "second login attempt");
        Assert.True(h.Logged("lehnt die Anmeldung ab"));
        Assert.NotEqual(MaState.Online, h.Client.State);
        srv.Mode = MaMode.Normal;
        await h.Online();
    }

    [Fact(Skip = Bug.Poll)]
    public async Task StaleSessionWithEchoingPingsReconnectsWithNewSession()
    {
        await using var srv = await Server();
        await using var h = new Harness(srv).Start();
        await h.Online();
        var firstSession = h.Client.Session;
        srv.Mode = MaMode.Stale;
        await Wait.AssertAsync(() => h.Logged("Executor-Daten"), "watchdog on missing playbacks", 8000);
        srv.Mode = MaMode.Normal;
        await Wait.AssertAsync(() => srv.Logins >= 2 && h.Client.State == MaState.Online, "second login", 8000);
        Assert.True(h.Client.Session > firstSession);
        Assert.Equal(srv.SessionsIssued, h.Client.Session);
        await Wait.AssertAsync(() => srv.PlaybackRequests.Any(p => p.Session == h.Client.Session), "polls with new session");
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ServerRestartOnSamePortComesBackOnline()
    {
        var srv = await Server();
        var port = srv.Port;
        await using var h = new Harness(srv).Start();
        await h.Online();
        await srv.StopAsync();
        await Wait.AssertAsync(() => h.Client.State != MaState.Online, "client noticed outage", 5000);
        await Wait.AssertAsync(() => h.LogCount("Neuer Verbindungsversuch") >= 2, "retries while down", 5000);

        await using var srv2 = new FakeMaServer();
        await srv2.StartAsync(port);
        await h.Online();
        Assert.Equal(1, srv2.Logins);
        Assert.Equal(srv2.SessionsIssued, h.Client.Session);
    }

    [Fact]
    public async Task NothingListeningRetriesWithoutHanging()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop(); // closed port
        await using var h = new Harness(new FakeMaServer(), () => $"ws://127.0.0.1:{port}/?ma=1").Start();
        await Wait.AssertAsync(() => h.LogCount("Neuer Verbindungsversuch") >= 3, "several retries", 6000);
        Assert.True(h.Logged("nicht erreichbar"));
        Assert.Equal(MaState.Offline, h.Client.State);
    }

    [Fact]
    public async Task BlackholeEndpointTimesOutAndRetries()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var accepted = new List<TcpClient>();
        var acceptLoop = Task.Run(async () =>
        {
            try { while (true) { var c = await l.AcceptTcpClientAsync(); lock (accepted) accepted.Add(c); } }
            catch (Exception) { /* listener stopped */ }
        });
        try
        {
            var port = ((IPEndPoint)l.LocalEndpoint).Port;
            await using var h = new Harness(new FakeMaServer(), () => $"ws://127.0.0.1:{port}/?ma=1").Start();
            await Wait.AssertAsync(() => { lock (accepted) return accepted.Count >= 2; }, "two connect attempts to the blackhole", 8000);
            Assert.True(h.Logged("Zeitüberschreitung"));
            Assert.NotEqual(MaState.Online, h.Client.State);
        }
        finally
        {
            l.Stop();
            lock (accepted) foreach (var c in accepted) c.Dispose();
            await acceptLoop;
        }
    }

    [Fact(Skip = Bug.Poll)]
    public async Task SessionZeroAfterLoginDropsAndLogsInAgain()
    {
        await using var srv = await Server(s => s.DropSessionAfterLogin = true);
        await using var h = new Harness(srv).Start();
        await Wait.AssertAsync(() => srv.Logins >= 2, "second login after drop", 8000);
        Assert.True(h.Logged("Sitzung verworfen"));
        srv.DropSessionAfterLogin = false;
        await h.Online();
        var logins = srv.Logins;
        await Task.Delay(500);
        Assert.Equal(logins, srv.Logins);
        Assert.Equal(MaState.Online, h.Client.State);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ReconnectNowReconnectsImmediatelyEvenDuringBackoff()
    {
        var slow = T.Fast with { ReconnectBase = TimeSpan.FromSeconds(30), ReconnectMax = TimeSpan.FromSeconds(30), ReconnectSlow = TimeSpan.FromSeconds(30) };
        await using var srv = await Server();
        await using var h = new Harness(srv, timings: slow).Start();
        await h.Online();

        h.Client.ReconnectNow();
        await Wait.AssertAsync(() => srv.Connections >= 2, "reconnect while online", 3000);
        await h.Online();

        // now park the client in a 30 s backoff and kick it
        srv.Mode = MaMode.Limit;
        h.Client.ReconnectNow();
        await Wait.AssertAsync(() => h.Logged("Verbindungslimit"), "limit reached", 3000);
        var connections = srv.Connections;
        await Task.Delay(300);
        Assert.Equal(connections, srv.Connections); // really waiting
        srv.Mode = MaMode.Normal;
        h.Client.ReconnectNow();
        await Wait.AssertAsync(() => h.Client.State == MaState.Online, "online without waiting for the backoff", 3000);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task MalformedFrameIsIgnored()
    {
        await using var srv = await Server(s => s.SendGarbage = true);
        await using var h = new Harness(srv).Start();
        await h.Online();
        await Task.Delay(600);
        Assert.Equal(MaState.Online, h.Client.State);
        Assert.Equal(1, srv.Connections);
        Assert.True(h.Logged("Unlesbare Nachricht"));
    }

    [Fact(Skip = Bug.Poll)]
    public async Task SendIsIgnoredOfflineAndDeliveredOnline()
    {
        await using var srv = await Server();
        await using var h = new Harness(srv);
        h.Client.Send(s => Ma2Requests.Command("Offline", s)); // not started yet
        h.Start();
        h.Client.Send(s => Ma2Requests.Command("StillConnecting", s));
        await h.Online();
        h.Client.Send(s => Ma2Requests.Command("Go+ Executor 1", s));
        await Wait.AssertAsync(() => srv.ReceivedJson.Any(j => j.TryGetProperty("command", out var c) && c.GetString() == "Go+ Executor 1"), "command arrives");
        var cmd = srv.ReceivedJson.First(j => j.TryGetProperty("command", out var c) && c.GetString() == "Go+ Executor 1");
        Assert.Equal(h.Client.Session, cmd.GetProperty("session").GetInt32());
        Assert.DoesNotContain(srv.ReceivedJson, j => j.TryGetProperty("command", out var c) && c.GetString() is "Offline" or "StillConnecting");

        await srv.StopAsync();
        await Wait.AssertAsync(() => h.Client.State != MaState.Online, "offline");
        h.Client.Send(s => throw new InvalidOperationException("builder must not run while offline"));
    }

    [Fact(Skip = Bug.Poll)]
    public async Task DisposeWhileOnlineSendsClose()
    {
        await using var srv = await Server();
        var h = new Harness(srv).Start();
        await h.Online();
        var session = h.Client.Session;
        await h.DisposeAsync();
        await Wait.AssertAsync(() => srv.Closes >= 1, "close request");
        Assert.Contains(srv.ReceivedJson, j => j.TryGetProperty("requestType", out var r) && r.GetString() == "close"
                                              && j.GetProperty("session").GetInt32() == session);
    }

    [Fact]
    public async Task DisposeWithoutStartAndDuringBackoffReturnsPromptly()
    {
        var c = new Ma2Client(() => new Ma2Endpoint("ws://127.0.0.1:1/", "u", "p"), _ => [], T.Fast);
        await c.DisposeAsync();

        var c2 = new Ma2Client(() => new Ma2Endpoint("ws://127.0.0.1:1/", "u", "p"), _ => [], T.Fast with { ReconnectBase = TimeSpan.FromSeconds(30) });
        c2.Start();
        await Task.Delay(300);
        var t = c2.DisposeAsync().AsTask();
        Assert.Same(t, await Task.WhenAny(t, Task.Delay(3000)));
    }
}
