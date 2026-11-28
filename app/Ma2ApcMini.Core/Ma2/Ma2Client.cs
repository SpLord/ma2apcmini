using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Ma2ApcMini.Core.Ma2;

public enum MaState
{
    Offline,
    Connecting,
    LoggingIn,
    Online,
}

public sealed record Ma2Endpoint(string Url, string User, string Password);

public sealed record Ma2Timings(
    TimeSpan ConnectTimeout,
    TimeSpan LoginTimeout,
    TimeSpan PlaybacksTimeout,
    TimeSpan SilenceTimeout,
    TimeSpan Heartbeat,
    TimeSpan Poll,
    TimeSpan ReconnectBase,
    TimeSpan ReconnectMax,
    TimeSpan ReconnectSlow)
{
    public static readonly Ma2Timings Default = new(
        ConnectTimeout: TimeSpan.FromSeconds(8),
        LoginTimeout: TimeSpan.FromSeconds(10),
        PlaybacksTimeout: TimeSpan.FromSeconds(10),
        SilenceTimeout: TimeSpan.FromSeconds(5),
        Heartbeat: TimeSpan.FromMilliseconds(1250),
        Poll: TimeSpan.FromMilliseconds(100),
        ReconnectBase: TimeSpan.FromSeconds(2),
        ReconnectMax: TimeSpan.FromSeconds(30),
        ReconnectSlow: TimeSpan.FromSeconds(15));
}

/// <summary>
/// Connection to the grandMA2 web remote that never gives up: the desk may be
/// closed, restarting, the network may drop, or the desk may silently drop our
/// session. Every such case ends in a reconnect with backoff.
/// </summary>
public sealed class Ma2Client : IAsyncDisposable
{
    private readonly Func<Ma2Endpoint> _endpoint;
    private readonly Func<int, IEnumerable<string>> _pollRequests;
    private readonly Ma2Timings _t;
    private readonly CancellationTokenSource _stop = new();
    private CancellationTokenSource _reconnectNow = new();
    private Task? _loop;
    private Connection? _current;
    private int _attempts;

    /// <param name="pollRequests">Requests to send every poll tick, given the session id.</param>
    public Ma2Client(Func<Ma2Endpoint> endpoint, Func<int, IEnumerable<string>> pollRequests, Ma2Timings? timings = null)
    {
        _endpoint = endpoint;
        _pollRequests = pollRequests;
        _t = timings ?? Ma2Timings.Default;
    }

    public event Action<MaState>? StateChanged;
    public event Action<string>? Log;
    /// <summary>A "playbacks" response (subtype 3 = buttons, 2 = faders).</summary>
    public event Action<int, JsonElement>? Playbacks;

    public MaState State { get; private set; } = MaState.Offline;
    public int Session => _current?.Session ?? 0;
    public DateTimeOffset LastPlaybacksAt => _current?.LastPlaybacks ?? default;

    public void Start() => _loop ??= Task.Run(RunAsync);

    /// <summary>Drop the current link (if any) and connect again right away, e.g. after a settings change.</summary>
    public void ReconnectNow()
    {
        _attempts = 0;
        var old = Interlocked.Exchange(ref _reconnectNow, new CancellationTokenSource());
        old.Cancel(); // not disposed: the run loop may still hold its token
    }

    /// <summary>Queues a request built for the current session. Ignored while not logged in.</summary>
    public void Send(Func<int, string> build)
    {
        var c = _current;
        if (c is null || !c.LoggedIn || c.Session <= 0) return;
        c.Enqueue(build(c.Session));
    }

    public async ValueTask DisposeAsync()
    {
        var c = _current;
        if (c is { LoggedIn: true, Session: > 0 })
        {
            c.Enqueue(Ma2Requests.Close(c.Session));
            await Task.Delay(150).ConfigureAwait(false);
        }
        _stop.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch { /* shutting down */ }
        }
        _stop.Dispose();
        _reconnectNow.Dispose();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var reconnectToken = _reconnectNow.Token;
            Drop drop;
            try
            {
                drop = await RunConnectionAsync(_endpoint(), reconnectToken).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                drop = new Drop("Unerwarteter Fehler in der MA-Verbindung: " + e.Message);
            }
            _current = null;
            SetState(MaState.Offline);
            if (_stop.IsCancellationRequested) break;
            if (reconnectToken.IsCancellationRequested)
            {
                continue; // settings changed: connect again immediately
            }
            if (drop.Reason is { } reason) Log?.Invoke(reason);

            var delay = NextDelay(drop.MinDelay);
            Log?.Invoke($"Neuer Verbindungsversuch zu grandMA2 in {Math.Round(delay.TotalSeconds)} s (Versuch {_attempts}) …");
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, _reconnectNow.Token);
            try { await Task.Delay(delay, wait.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private TimeSpan NextDelay(TimeSpan minDelay)
    {
        var ms = Math.Min(_t.ReconnectMax.TotalMilliseconds, _t.ReconnectBase.TotalMilliseconds * Math.Pow(2, _attempts));
        _attempts++;
        return TimeSpan.FromMilliseconds(Math.Max(ms, minDelay.TotalMilliseconds));
    }

    private async Task<Drop> RunConnectionAsync(Ma2Endpoint ep, CancellationToken reconnect)
    {
        using var conn = new Connection(CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, reconnect));
        SetState(MaState.Connecting);
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(conn.Token))
        {
            timeout.CancelAfter(_t.ConnectTimeout);
            try
            {
                await conn.Ws.ConnectAsync(new Uri(ep.Url), timeout.Token).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (conn.Token.IsCancellationRequested) return new Drop(null);
                var why = timeout.IsCancellationRequested ? "Zeitüberschreitung" : e.Message;
                return new Drop($"grandMA2 unter {ep.Url} nicht erreichbar ({why})");
            }
        }

        Log?.Invoke("Verbunden mit grandMA2, melde an …");
        SetState(MaState.LoggingIn);
        conn.OpenedAt = DateTimeOffset.UtcNow;
        conn.LastMessage = conn.OpenedAt;
        _current = conn;

        var tasks = new[]
        {
            SendLoopAsync(conn),
            TickLoopAsync(conn),
            ReceiveLoopAsync(conn, ep),
        };
        await Task.WhenAny(tasks).ConfigureAwait(false);
        conn.Cancel();
        try { await Task.WhenAll(tasks).ConfigureAwait(false); } catch { /* reason is recorded in conn */ }
        conn.Ws.Abort();
        return conn.DropInfo ?? new Drop("Verbindung zu grandMA2 beendet");
    }

    private static async Task SendLoopAsync(Connection c)
    {
        try
        {
            await foreach (var msg in c.Outgoing.Reader.ReadAllAsync(c.Token).ConfigureAwait(false))
            {
                await c.Ws.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, true, c.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            c.SetDrop(new Drop("Senden an grandMA2 fehlgeschlagen: " + e.Message));
        }
    }

    private async Task TickLoopAsync(Connection c)
    {
        var nextHeartbeat = DateTimeOffset.UtcNow + _t.Heartbeat;
        try
        {
            while (!c.Token.IsCancellationRequested)
            {
                await Task.Delay(_t.Poll, c.Token).ConfigureAwait(false);
                var now = DateTimeOffset.UtcNow;
                if (c.LoggedIn && c.Session > 0 && c.Outgoing.Reader.Count < 50)
                {
                    foreach (var request in _pollRequests(c.Session)) c.Enqueue(request);
                }
                if (now < nextHeartbeat) continue;
                nextHeartbeat = now + _t.Heartbeat;

                // ping only with a real session - "session 0" would start a new login
                if (c.Session > 0) c.Enqueue(Ma2Requests.Session(c.Session));
                if (Watchdog(c, now) is { } drop)
                {
                    c.SetDrop(drop);
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            // never let a bug here end the link silently
            c.SetDrop(new Drop("Interner Fehler in der MA-Verbindung: " + e.Message));
            Engine.ErrorReporter.Capture(e, "ma2.tick");
        }
    }

    private Drop? Watchdog(Connection c, DateTimeOffset now)
    {
        var silent = now - c.LastMessage;
        if (silent > _t.SilenceTimeout)
            return new Drop($"Watchdog: keine Antwort von grandMA2 seit {Math.Round(silent.TotalSeconds)} s, verbinde neu");
        if (!c.LoggedIn && now - c.OpenedAt > _t.LoginTimeout)
            return new Drop("Watchdog: Anmeldung bei grandMA2 nicht abgeschlossen, verbinde neu");
        if (c.LoggedIn && now - c.LastPlaybacks > _t.PlaybacksTimeout)
            return new Drop("Watchdog: grandMA2 schickt keine Executor-Daten mehr (Sitzung verloren?), verbinde neu");
        return null;
    }

    private async Task ReceiveLoopAsync(Connection c, Ma2Endpoint ep)
    {
        var buffer = new byte[64 * 1024];
        var message = new MemoryStream();
        try
        {
            while (!c.Token.IsCancellationRequested)
            {
                var result = await c.Ws.ReceiveAsync(buffer, c.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    c.SetDrop(new Drop("grandMA2 hat die Verbindung geschlossen"));
                    return;
                }
                message.Write(buffer, 0, result.Count);
                if (!result.EndOfMessage) continue;

                c.LastMessage = DateTimeOffset.UtcNow;
                var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                if (result.MessageType != WebSocketMessageType.Text) continue;
                try
                {
                    if (Handle(c, ep, text) is { } drop)
                    {
                        c.SetDrop(drop);
                        return;
                    }
                }
                catch (JsonException e)
                {
                    // one malformed frame must not take the whole link down
                    Log?.Invoke("Unlesbare Nachricht von grandMA2 ignoriert: " + e.Message);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            c.SetDrop(new Drop("Verbindung zu grandMA2 abgebrochen: " + e.Message));
        }
    }

    private Drop? Handle(Connection c, Ma2Endpoint ep, string text)
    {
        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;

        if (Str(root, "status") == "server ready")
        {
            c.Enqueue(Ma2Requests.Session(0));
        }
        var responseType = Str(root, "responseType");
        if (responseType == "connections_limit_reached")
        {
            // often only temporary: right after a reconnect the desk may still hold our old session
            return new Drop("grandMA2: Verbindungslimit der Web-Remote erreicht. Platz freigeben unter Setup → Console → Global Settings. Versuche es weiter …", _t.ReconnectSlow);
        }
        var session = Int(root, "session");
        if (root.TryGetProperty("forceLogin", out var fl) && fl.ValueKind == JsonValueKind.True && session is { } s)
        {
            c.Session = s;
            c.Enqueue(Ma2Requests.Login(ep.User, ep.Password, s));
        }
        if (session == 0)
        {
            if (c.LoggedIn) return new Drop("grandMA2 hat unsere Sitzung verworfen, melde neu an");
            c.Enqueue(Ma2Requests.Session(c.Session));
        }
        else if (session == -1)
        {
            return new Drop($"grandMA2: Remote-Login ist aus oder Benutzer \"{ep.User}\" fehlt. In MA einschalten bzw. anlegen. Versuche es weiter …", _t.ReconnectSlow);
        }
        else if (session is { } valid)
        {
            c.Session = valid;
        }

        if (responseType == "login")
        {
            if (root.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.True)
            {
                c.LoggedIn = true;
                c.LastPlaybacks = DateTimeOffset.UtcNow;
                _attempts = 0;
                Log?.Invoke($"Bei grandMA2 angemeldet (Sitzung {c.Session})");
                SetState(MaState.Online);
            }
            else
            {
                return new Drop($"grandMA2 lehnt die Anmeldung ab – Benutzer \"{ep.User}\" und Passwort prüfen. Versuche es weiter …", _t.ReconnectSlow);
            }
        }
        else if (responseType == "playbacks")
        {
            c.LastPlaybacks = DateTimeOffset.UtcNow;
            Playbacks?.Invoke(Int(root, "responseSubType") ?? 0, root);
        }
        return null;
    }

    private void SetState(MaState state)
    {
        if (State == state) return;
        State = state;
        StateChanged?.Invoke(state);
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private sealed record Drop(string? Reason, TimeSpan MinDelay = default);

    private sealed class Connection(CancellationTokenSource cts) : IDisposable
    {
        private readonly object _gate = new();
        private Drop? _drop;

        public ClientWebSocket Ws { get; } = new();
        public Channel<string> Outgoing { get; } = Channel.CreateUnbounded<string>();
        public CancellationToken Token => cts.Token;
        public volatile int Session;
        public volatile bool LoggedIn;
        public DateTimeOffset OpenedAt;
        public DateTimeOffset LastMessage { get { lock (_gate) return _lastMessage; } set { lock (_gate) _lastMessage = value; } }
        public DateTimeOffset LastPlaybacks { get { lock (_gate) return _lastPlaybacks; } set { lock (_gate) _lastPlaybacks = value; } }
        private DateTimeOffset _lastMessage;
        private DateTimeOffset _lastPlaybacks;

        public Drop? DropInfo { get { lock (_gate) return _drop; } }

        public void Enqueue(string message) => Outgoing.Writer.TryWrite(message);

        public void SetDrop(Drop drop)
        {
            lock (_gate) _drop ??= drop;
            Cancel();
        }

        public void Cancel()
        {
            try { cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        public void Dispose()
        {
            Outgoing.Writer.TryComplete();
            Ws.Dispose();
            cts.Dispose();
        }
    }
}
