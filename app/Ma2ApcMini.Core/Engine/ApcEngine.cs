using System.Text.Json;
using Ma2ApcMini.Core.Demo;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Core.Engine;

/// <summary>
/// Ties grandMA2, the APC mini and the on-screen preview together. Input from
/// the device and from the preview takes the same path; the LED state is
/// computed once and both the device and the preview show it.
/// </summary>
public sealed class ApcEngine : IAsyncDisposable
{
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);
    public static readonly TimeSpan MidiPollInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan LedRefreshInterval = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan StatusLogInterval = TimeSpan.FromMinutes(5);

    private readonly object _gate = new();
    private readonly MidiSupervisor? _midi;
    private readonly Ma2Client _ma;
    private readonly Func<DateTimeOffset> _now;
    private readonly Dictionary<int, LedCommand> _sentToDevice = new();
    private readonly CancellationTokenSource _stop = new();
    private AppSettings _settings;
    private PadMap _map;
    private LedRenderer _renderer;
    private InputRouter _router;
    private Dictionary<int, ExecState> _buttons = new();
    private Dictionary<int, ExecState> _faders = new();
    private int _pulse = 1;
    private DeviceModel _model;
    private ModelSource _modelSource;
    private DeviceState? _published;
    private DateTimeOffset _lastKeyAt;
    private DateTimeOffset _nextMidiPoll;
    private DateTimeOffset _nextLedRefresh;
    private DateTimeOffset _nextStatusLog;
    private Task? _loop;
    private DemoDesk? _demo;

    public ApcEngine(AppSettings settings, IMidiBackend? midiBackend, Ma2Timings? timings = null, Func<DateTimeOffset>? now = null)
    {
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _settings = settings.Normalized();
        (_model, _modelSource) = ResolveModel(null, null);
        _map = new PadMap(Layout.For(_settings.Layout), DeviceProfile.For(_model));
        _renderer = new LedRenderer(_map, _settings);
        _router = new InputRouter(_map, _settings);

        if (_settings.DemoDesk) StartDemo();
        _ma = new Ma2Client(Endpoint, PollRequests, timings);
        _ma.Log += Log;
        _ma.StateChanged += OnMaStateChanged;
        _ma.Playbacks += OnPlaybacks;

        if (midiBackend is not null)
        {
            _midi = new MidiSupervisor(midiBackend, _now);
            _midi.SetPreferredPort(_settings.MidiPort);
            _midi.Log += Log;
            _midi.Input += HandleInput;
            _midi.Connected += (_, model) => OnDeviceChanged(model, ModelSource.PortName);
            _midi.ModelIdentified += model => OnDeviceChanged(model, ModelSource.Identity);
            _midi.Lost += _ => OnDeviceChanged(null, ModelSource.Virtual);
        }
    }

    public event Action<LogEntry>? LogAdded;
    public event Action<DeviceState>? DeviceStateChanged;
    public event Action<EngineStatus>? StatusChanged;

    public AppSettings Settings { get { lock (_gate) return _settings; } }
    public DeviceState? CurrentState { get { lock (_gate) return _published; } }

    public void Start()
    {
        Log("ma2apcmini startet");
        _ma.Start();
        _loop ??= Task.Run(LoopAsync);
    }

    /// <summary>Key press, key release or fader move from the device or the preview.</summary>
    public void HandleInput(InputEvent input)
    {
        List<Func<int, string>> requests;
        lock (_gate)
        {
            _lastKeyAt = _now();
            requests = _router.Handle(input, _lastKeyAt);
            RefreshLocked();
        }
        foreach (var r in requests) _ma.Send(r);
        PublishStatus();
    }

    public void ApplySettings(AppSettings settings)
    {
        settings = settings.Normalized();
        bool reconnect;
        lock (_gate)
        {
            var old = _settings;
            _settings = settings;
            reconnect = old.MaUrl != settings.MaUrl || old.User != settings.User || old.Password != settings.Password
                || old.DemoDesk != settings.DemoDesk;
            if (settings.DemoDesk && _demo is null) StartDemo();
            if (old.Device != settings.Device)
            {
                (_model, _modelSource) = ResolveModel(_midi?.IsConnected == true ? _midi.Model : null,
                    _midi?.IsConnected == true ? ModelSource.PortName : null);
            }
            RebuildLocked();
        }
        _midi?.SetPreferredPort(settings.MidiPort);
        if (reconnect)
        {
            Log(settings.DemoDesk ? "Demo-Pult eingeschaltet (simulierte grandMA2 auf diesem Computer)"
                : "Verbindungsdaten geändert, verbinde neu mit " + settings.MaUrl);
            _ma.ReconnectNow();
        }
        if (!settings.DemoDesk) StopDemo();
        PublishStatus();
    }

    public EngineStatus Status()
    {
        lock (_gate)
        {
            return new EngineStatus(_ma.State, _ma.Session, _ma.LastPlaybacksAt, _midi?.IsConnected == true,
                _midi?.PortName, _model, _modelSource, _lastKeyAt, _router.ButtonPage, _router.FaderPage, _settings.DemoDesk);
        }
    }

    /// <summary>One engine step; called every <see cref="TickInterval"/> by the run loop (and directly by tests).</summary>
    internal void Tick()
    {
        var now = _now();
        if (_midi is not null && now >= _nextMidiPoll)
        {
            _nextMidiPoll = now + MidiPollInterval;
            _midi.Tick();
        }
        List<Func<int, string>> requests;
        lock (_gate)
        {
            if (now >= _nextLedRefresh)
            {
                // forget what we think the pads show, so a power-cycled device gets repainted
                _nextLedRefresh = now + LedRefreshInterval;
                _sentToDevice.Clear();
            }
            requests = _router.FlushFaders(now);
            RefreshLocked();
        }
        foreach (var r in requests) _ma.Send(r);
        if (now >= _nextStatusLog)
        {
            if (_nextStatusLog != default) LogStatus(now);
            _nextStatusLog = now + StatusLogInterval;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_loop is not null)
        {
            try { await _loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
        lock (_gate)
        {
            // leave the pads dark instead of frozen on the last state
            foreach (var note in _map.Profile.LedNotes()) _midi?.Send(note, LedCommand.Off);
        }
        await _ma.DisposeAsync().ConfigureAwait(false);
        StopDemo();
        _midi?.Dispose();
        _stop.Dispose();
    }

    private async Task LoopAsync()
    {
        using var timer = new PeriodicTimer(TickInterval);
        while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false))
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                Log("Interner Fehler: " + e.Message);
                ErrorReporter.Capture(e, "engine.tick");
            }
        }
    }

    private Ma2Endpoint Endpoint()
    {
        lock (_gate)
        {
            if (_settings.DemoDesk && _demo is not null)
            {
                return new Ma2Endpoint($"ws://127.0.0.1:{_demo.Port}/?ma=1", _settings.User, _settings.Password);
            }
            return new Ma2Endpoint(_settings.MaUrl, _settings.User, _settings.Password);
        }
    }

    private void StartDemo()
    {
        _demo = new DemoDesk();
        _demo.Start();
    }

    private void StopDemo()
    {
        DemoDesk? demo;
        lock (_gate)
        {
            demo = _demo;
            _demo = null;
        }
        if (demo is not null) _ = demo.DisposeAsync().AsTask();
    }

    private IEnumerable<string> PollRequests(int session)
    {
        Layout layout;
        int buttonPage, faderPage;
        lock (_gate)
        {
            layout = _map.Layout;
            buttonPage = _router.ButtonPage;
            faderPage = _router.FaderPage;
        }
        return
        [
            Ma2Requests.Playbacks(layout.ButtonPollStart, layout.ButtonPollCount, buttonPage, 3, session),
            Ma2Requests.Playbacks(layout.FaderPollStart, layout.FaderPollCount, faderPage, 2, session),
        ];
    }

    private void OnPlaybacks(int subType, JsonElement response)
    {
        lock (_gate)
        {
            var layout = _map.Layout;
            if (subType == 3)
            {
                _buttons = PlaybacksParser.Parse(response, layout.ButtonPollStart);
                // pulsing counter for running pads: 1..9 keeps them visible at the dimmest step
                _pulse = _pulse % 9 + 1;
            }
            else if (subType == 2)
            {
                _faders = PlaybacksParser.Parse(response, layout.FaderPollStart);
            }
            RefreshLocked();
        }
    }

    private void OnMaStateChanged(MaState state)
    {
        lock (_gate)
        {
            if (state != MaState.Online)
            {
                _buttons = new();
                _faders = new();
            }
            RefreshLocked();
        }
        PublishStatus();
    }

    private void OnDeviceChanged(DeviceModel? detected, ModelSource source)
    {
        lock (_gate)
        {
            var (model, modelSource) = ResolveModel(detected, detected is null ? null : source);
            if (model != _model || modelSource != _modelSource)
            {
                _model = model;
                _modelSource = modelSource;
                RebuildLocked();
            }
            // a (re)opened device starts dark: repaint everything
            _sentToDevice.Clear();
            RefreshLocked();
        }
        PublishStatus();
    }

    private (DeviceModel, ModelSource) ResolveModel(DeviceModel? detected, ModelSource? source)
    {
        return _settings.Device switch
        {
            DeviceChoice.Mk1 => (DeviceModel.Mk1, ModelSource.Settings),
            DeviceChoice.Mk2 => (DeviceModel.Mk2, ModelSource.Settings),
            _ when detected is { } d => (d, source ?? ModelSource.PortName),
            _ => (DeviceModel.Mk2, ModelSource.Virtual),
        };
    }

    private void RebuildLocked()
    {
        _map = new PadMap(Layout.For(_settings.Layout), DeviceProfile.For(_model));
        _renderer = new LedRenderer(_map, _settings);
        _router.Configure(_map, _settings);
        _sentToDevice.Clear();
        RefreshLocked();
    }

    private void RefreshLocked()
    {
        var inputs = new LedInputs(_buttons, _faders, _router.ButtonPage, _router.Blackout, _pulse, _ma.State == MaState.Online);
        var leds = _renderer.Render(inputs);
        if (_midi?.IsConnected == true)
        {
            foreach (var (note, led) in leds)
            {
                if (_sentToDevice.TryGetValue(note, out var sent) && sent == led) continue;
                _sentToDevice[note] = led;
                _midi.Send(note, led);
            }
        }
        var faders = _router.FaderPositions.ToArray();
        if (_published is not null && _published.Model == _model && SameLeds(_published.Leds, leds)
            && _published.FaderPositions.SequenceEqual(faders)) return;
        _published = new DeviceState(_model, leds, faders);
        DeviceStateChanged?.Invoke(_published);
    }

    private static bool SameLeds(IReadOnlyDictionary<int, LedCommand> a, IReadOnlyDictionary<int, LedCommand> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v == kv.Value);

    private void PublishStatus() => StatusChanged?.Invoke(Status());

    private void LogStatus(DateTimeOffset now)
    {
        var s = Status();
        var ma = s.MaState == MaState.Online
            ? $"angemeldet, Sitzung {s.Session}, letzte Daten vor {(int)(now - s.LastDataAt).TotalSeconds} s"
            : s.MaState == MaState.Offline ? "offline, versuche weiter" : "verbinde";
        var apc = s.ApcConnected
            ? $"verbunden, letzte Taste {(s.LastKeyAt == default ? "noch keine" : $"vor {(int)(now - s.LastKeyAt).TotalSeconds} s")}"
            : "nicht verbunden";
        Log($"[Status] grandMA2: {ma} | APC mini: {apc}");
    }

    private void Log(string message) => LogAdded?.Invoke(new LogEntry(DateTimeOffset.Now, message));
}
