namespace Ma2ApcMini.Core.Device;

/// <summary>
/// Keeps the APC mini open: finds it in the port list, notices when it is
/// unplugged or stops answering (USB power saving, driver hiccup) and reopens
/// it. Call <see cref="Tick"/> every couple of seconds.
/// </summary>
public sealed class MidiSupervisor : IDisposable
{
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    private readonly IMidiBackend _backend;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _gate = new();
    private IMidiConnection? _connection;
    private PortMatcher.Match? _ports;
    private bool _probeSupported;
    private DateTimeOffset _lastProbeReply;
    private DeviceModel? _modelByIdentity;
    private string _preferredPort = "";
    private bool _waitingLogged;

    public MidiSupervisor(IMidiBackend backend, Func<DateTimeOffset>? now = null)
    {
        _backend = backend;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public event Action<string>? Log;
    /// <summary>Device opened (port name, model from the port name).</summary>
    public event Action<string, DeviceModel?>? Connected;
    /// <summary>The identity reply told us the exact model.</summary>
    public event Action<DeviceModel>? ModelIdentified;
    public event Action<string>? Lost;
    public event Action<InputEvent>? Input;

    public bool IsConnected { get { lock (_gate) return _connection is not null; } }
    public string? PortName { get { lock (_gate) return _ports?.Input; } }
    public DeviceModel? Model { get { lock (_gate) return _modelByIdentity ?? _ports?.ModelByName; } }
    private long _sent;
    public long SentMessages => Interlocked.Read(ref _sent);

    public void SetPreferredPort(string port)
    {
        lock (_gate)
        {
            if (string.Equals(_preferredPort, port, StringComparison.Ordinal)) return;
            _preferredPort = port;
            _waitingLogged = false;
        }
        LoseDevice("MIDI-Port geändert");
    }

    public void Tick()
    {
        PortMatcher.Match? match;
        try
        {
            match = PortMatcher.Find(_backend.InputNames(), _backend.OutputNames(), _preferredPort);
        }
        catch (Exception e)
        {
            Log?.Invoke("MIDI-Ports können nicht gelesen werden: " + e.Message);
            match = null;
        }

        if (!IsConnected)
        {
            if (match is null)
            {
                if (!_waitingLogged) Log?.Invoke("APC mini nicht gefunden – warte darauf …");
                _waitingLogged = true;
                return;
            }
            TryOpen(match);
            return;
        }

        bool stillThere;
        bool probeExpired;
        lock (_gate)
        {
            stillThere = match is not null && match.Input == _ports!.Input && match.Output == _ports.Output;
            probeExpired = _probeSupported && _now() - _lastProbeReply > ProbeTimeout;
            // must answer again after the reopen before this check is re-armed,
            // so a device that simply stops answering probes is reopened only once
            if (probeExpired) _probeSupported = false;
        }
        if (!stillThere)
        {
            LoseDevice("APC mini getrennt");
            return;
        }
        if (probeExpired)
        {
            LoseDevice("APC mini antwortet nicht mehr");
            return;
        }
        SendRaw(MidiCodec.IdentityRequest);
    }

    public void Send(int note, LedCommand led) => SendRaw(MidiCodec.Encode(note, led));

    public void SendRaw(byte[] message)
    {
        IMidiConnection? connection;
        lock (_gate) connection = _connection;
        if (connection is null) return;
        try
        {
            connection.Send(message);
            Interlocked.Increment(ref _sent);
        }
        catch (Exception e)
        {
            LoseDevice("Senden an APC mini fehlgeschlagen (" + e.Message + ")");
        }
    }

    private void TryOpen(PortMatcher.Match match)
    {
        IMidiConnection connection;
        try
        {
            connection = _backend.Open(match.Input, match.Output);
        }
        catch (Exception e)
        {
            Log?.Invoke($"APC mini \"{match.Input}\" lässt sich nicht öffnen: {e.Message}");
            return;
        }
        lock (_gate)
        {
            _connection = connection;
            _ports = match;
            _modelByIdentity = null;
            _lastProbeReply = _now();
            _waitingLogged = false;
        }
        connection.MessageReceived += OnMessage;
        Log?.Invoke($"APC mini verbunden: \"{match.Input}\"");
        Connected?.Invoke(match.Input, match.ModelByName);
        SendRaw(MidiCodec.IdentityRequest);
    }

    private void OnMessage(byte[] data)
    {
        if (MidiCodec.IsIdentityReply(data))
        {
            DeviceModel? model = MidiCodec.ModelFromIdentity(data);
            bool changed;
            lock (_gate)
            {
                _probeSupported = true;
                _lastProbeReply = _now();
                changed = model is not null && _modelByIdentity != model;
                if (changed) _modelByIdentity = model;
            }
            if (changed) ModelIdentified?.Invoke(model!.Value);
            return;
        }
        if (MidiCodec.Decode(data) is { } input) Input?.Invoke(input);
    }

    private void LoseDevice(string reason)
    {
        IMidiConnection? connection;
        lock (_gate)
        {
            connection = _connection;
            _connection = null;
        }
        if (connection is null) return;
        connection.MessageReceived -= OnMessage;
        try { connection.Dispose(); } catch { /* port is gone anyway */ }
        Log?.Invoke(reason + " – warte, bis es wieder da ist …");
        Lost?.Invoke(reason);
    }

    public void Dispose() => LoseDevice("Programm wird beendet");
}
