using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Tests;

public class MidiSupervisorTests
{
    private readonly FakeMidiBackend _backend = new();
    private DateTimeOffset _clock = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly MidiSupervisor _sup;
    private readonly List<string> _log = [];
    private readonly List<(string Port, DeviceModel? Model)> _connected = [];
    private readonly List<string> _lost = [];
    private readonly List<DeviceModel> _identified = [];
    private readonly List<InputEvent> _inputs = [];

    public MidiSupervisorTests()
    {
        _sup = new MidiSupervisor(_backend, () => _clock);
        _sup.Log += _log.Add;
        _sup.Connected += (p, m) => _connected.Add((p, m));
        _sup.Lost += _lost.Add;
        _sup.ModelIdentified += _identified.Add;
        _sup.Input += _inputs.Add;
    }

    private void Advance(double seconds) => _clock += TimeSpan.FromSeconds(seconds);

    [Fact]
    public void NoDeviceLogsWaitingOnce()
    {
        _sup.Tick();
        _sup.Tick();
        _sup.Tick();
        Assert.Empty(_connected);
        Assert.False(_sup.IsConnected);
        Assert.Single(_log, l => l.Contains("nicht gefunden"));
    }

    [Fact]
    public void DeviceAppearsConnectsAndRequestsIdentity()
    {
        _sup.Tick();
        _backend.Plug();
        _sup.Tick();
        Assert.Equal([("APC mini mk2 Control", (DeviceModel?)DeviceModel.Mk2)], _connected);
        Assert.True(_sup.IsConnected);
        Assert.Equal("APC mini mk2 Control", _sup.PortName);
        Assert.Equal(DeviceModel.Mk2, _sup.Model);
        Assert.Equal(1, _backend.Last.IdentityRequests);
        Assert.True(_sup.SentMessages >= 1);
    }

    [Fact]
    public void OpenFailureIsLoggedAndRetried()
    {
        _backend.Plug();
        _backend.FailOpen = true;
        _sup.Tick();
        Assert.False(_sup.IsConnected);
        Assert.Contains(_log, l => l.Contains("lässt sich nicht öffnen"));
        _backend.FailOpen = false;
        _sup.Tick();
        Assert.True(_sup.IsConnected);
    }

    [Fact]
    public void UnplugRaisesLostAndReopensWhenBack()
    {
        _backend.Plug();
        _sup.Tick();
        var first = _backend.Last;
        _backend.Unplug();
        _sup.Tick();
        Assert.False(_sup.IsConnected);
        Assert.Single(_lost);
        Assert.Contains("getrennt", _lost[0]);
        Assert.True(first.Disposed);
        _sup.Tick(); // still gone: nothing more
        Assert.Single(_lost);
        _backend.Plug();
        _sup.Tick();
        Assert.True(_sup.IsConnected);
        Assert.Equal(2, _connected.Count);
        Assert.Equal(2, _backend.Opened.Count);
    }

    [Fact]
    public void IdentityReplyIdentifiesModel()
    {
        _backend.Plug("APC MINI");
        _sup.Tick();
        Assert.Equal(DeviceModel.Mk1, _sup.Model);
        _backend.Last.Raise(Identity.Mk2);
        Assert.Equal([DeviceModel.Mk2], _identified);
        Assert.Equal(DeviceModel.Mk2, _sup.Model);
        _backend.Last.Raise(Identity.Mk2); // same model again: no second event
        Assert.Single(_identified);
    }

    [Fact]
    public void SilentDeviceIsLostOnceThenReopenedAndNotLostAgainUntilItAnswers()
    {
        _backend.Plug();
        _sup.Tick();
        _backend.Last.Raise(Identity.Mk2); // arms the probe
        Advance(5);
        _sup.Tick();
        Assert.Empty(_lost);
        Advance(6); // > 10 s since the last reply
        _sup.Tick();
        Assert.Single(_lost);
        Assert.Contains("antwortet nicht mehr", _lost[0]);
        Assert.False(_sup.IsConnected);

        _sup.Tick(); // reopened
        Assert.True(_sup.IsConnected);
        Assert.Equal(2, _connected.Count);

        Advance(60);
        _sup.Tick();
        _sup.Tick();
        Assert.Single(_lost); // not armed: no further loss for silence
        Assert.True(_sup.IsConnected);

        _backend.Last.Raise(Identity.Mk2); // answers again: re-armed
        Advance(11);
        _sup.Tick();
        Assert.Equal(2, _lost.Count);
    }

    [Fact]
    public void DeviceThatNeverAnswersProbesIsNeverDropped()
    {
        _backend.Plug();
        _sup.Tick();
        Advance(3600);
        _sup.Tick();
        Assert.Empty(_lost);
        Assert.True(_sup.IsConnected);
    }

    [Fact]
    public void SendFailureLosesDevice()
    {
        _backend.Plug();
        _sup.Tick();
        _backend.Last.ThrowOnSend = true;
        _sup.Send(0, new LedCommand(5));
        Assert.False(_sup.IsConnected);
        Assert.Single(_lost);
        Assert.Contains("Senden", _lost[0]);
        _sup.Send(0, new LedCommand(5)); // no connection: ignored, no throw
    }

    [Fact]
    public void IncomingNoteBecomesInputEvent()
    {
        _backend.Plug();
        _sup.Tick();
        _backend.Last.Raise(0x90, 20, 127);
        _backend.Last.Raise(0x90, 20, 0);
        _backend.Last.Raise(0xB0, 48, 64);
        _backend.Last.Raise(0xE0, 1, 1);
        Assert.Equal([InputEvent.Press(20), InputEvent.Release(20), InputEvent.Fader(48, 64)], _inputs);
    }

    [Fact]
    public void SendEncodesLedCommands()
    {
        _backend.Plug();
        _sup.Tick();
        _sup.Send(5, new LedCommand(21, 3));
        _sup.Send(6, LedCommand.FromRgb("#FF0000"));
        Assert.Equal(1, _backend.Last.NoteOnCount);
        Assert.Equal(1, _backend.Last.SysexRgbCount);
    }

    [Fact]
    public void PreferredPortChangeReopens()
    {
        _backend.Inputs = ["APC mini mk2 Control", "APC mini mk2 Notes"];
        _backend.Outputs = ["APC mini mk2 Control", "APC mini mk2 Notes"];
        _sup.Tick();
        Assert.Equal("APC mini mk2 Control", _sup.PortName);
        _sup.SetPreferredPort("APC mini mk2 Notes");
        Assert.Single(_lost);
        _sup.Tick();
        Assert.Equal("APC mini mk2 Notes", _sup.PortName);
        _sup.SetPreferredPort("APC mini mk2 Notes"); // unchanged: nothing
        Assert.Single(_lost);
    }

    [Fact]
    public void BackendExceptionIsLogged()
    {
        var sup = new MidiSupervisor(new ThrowingBackend());
        var log = new List<string>();
        sup.Log += log.Add;
        sup.Tick();
        Assert.Contains(log, l => l.Contains("MIDI-Ports"));
    }

    [Fact]
    public void DisposeClosesConnection()
    {
        _backend.Plug();
        _sup.Tick();
        _sup.Dispose();
        Assert.True(_backend.Last.Disposed);
        Assert.False(_sup.IsConnected);
    }

    private sealed class ThrowingBackend : IMidiBackend
    {
        public IReadOnlyList<string> InputNames() => throw new InvalidOperationException("boom");
        public IReadOnlyList<string> OutputNames() => [];
        public IMidiConnection Open(string i, string o) => throw new NotSupportedException();
    }
}
