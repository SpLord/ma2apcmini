using System.Text.Json;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Tests;

public class EngineTests
{
    private sealed class Rig : IAsyncDisposable
    {
        public readonly FakeMaServer Server = new();
        public readonly FakeMidiBackend Midi = new();
        public ApcEngine Engine = null!;
        public readonly List<DeviceState> States = [];
        public readonly List<string> Log = [];
        private TimeSpan _offset;

        public DateTimeOffset Now() => DateTimeOffset.UtcNow + _offset;
        /// <summary>Jumps the engine clock forward so the next tick polls MIDI / refreshes LEDs.</summary>
        public void Jump(TimeSpan by) => _offset += by;

        public async Task StartAsync(bool withMidi = true, bool plug = true, Func<AppSettings, AppSettings>? tweak = null, int port = 0)
        {
            await Server.StartAsync(port);
            if (plug) Midi.Plug();
            var settings = new AppSettings { MaHost = "127.0.0.1", MaPort = Server.Port };
            if (tweak is not null) settings = tweak(settings);
            Engine = new ApcEngine(settings, withMidi ? Midi : null, T.Fast, Now);
            Engine.DeviceStateChanged += s => { lock (States) States.Add(s); };
            Engine.LogAdded += l => { lock (Log) Log.Add(l.Message); };
            Engine.Start();
        }

        public Task OnlineAsync() => Wait.AssertAsync(() => Engine.Status().MaState == MaState.Online, "engine online", 8000);

        public async ValueTask DisposeAsync()
        {
            if (Engine is not null) await Engine.DisposeAsync();
            await Server.DisposeAsync();
        }
    }

    [Fact(Skip = Bug.Poll)]
    public async Task LedsReachTheDeviceAfterLoginAndPlaybacks()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "device opened");
        await rig.OnlineAsync();
        await Wait.AssertAsync(() => rig.Engine.CurrentState?.Led(16).Rgb == "#FF5400", "pad 16 programmed color", 8000);
        Assert.True(rig.Midi.Last.SysexRgbCount > 0);
        Assert.Equal(DeviceModel.Mk2, rig.Engine.CurrentState!.Model);
        Assert.Equal(new LedCommand(1), rig.Engine.CurrentState.Led(112)); // page 0 scene LED
        lock (rig.States) Assert.NotEmpty(rig.States);
        var st = rig.Engine.Status();
        Assert.True(st.ApcConnected);
        Assert.Equal("APC mini mk2 Control", st.PortName);
        Assert.Equal(ModelSource.PortName, st.ModelSource);
        Assert.Equal(rig.Server.SessionsIssued, st.Session);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task MidiNoteOnReachesServerWithCurrentSession()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await rig.OnlineAsync();
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "device");
        rig.Midi.Last.Raise(0x90, 20, 127);
        rig.Midi.Last.Raise(0x90, 20, 0);
        await Wait.AssertAsync(() => rig.Server.Keys.Count >= 2, "two key events");
        Assert.All(rig.Server.Keys, k => { Assert.Equal(k.CurrentSession, k.Session); Assert.Equal(1, k.Session); });
        var json = rig.Server.ReceivedJson.Where(j => j.TryGetProperty("pressed", out _)).ToList();
        Assert.Equal(179, json[0].GetProperty("execIndex").GetInt32()); // note 20 = column 4 of the top executor row
        Assert.True(json[0].GetProperty("pressed").GetBoolean());
        Assert.False(json[1].GetProperty("pressed").GetBoolean());
        Assert.True(rig.Engine.Status().LastKeyAt > default(DateTimeOffset));
    }

    [Fact(Skip = Bug.Poll)]
    public async Task KeyPressAfterRelogUsesTheNewSession()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await rig.OnlineAsync();
        rig.Server.DropAll();
        await Wait.AssertAsync(() => rig.Server.Logins >= 2 && rig.Engine.Status().Session == 2 && rig.Engine.Status().MaState == MaState.Online,
            "re-login with new session", 8000);
        rig.Midi.Last.Raise(0x90, 20, 127);
        await Wait.AssertAsync(() => rig.Server.Keys.Count >= 1, "key after re-login");
        var k = rig.Server.Keys.Last();
        Assert.Equal(2, k.Session);
        Assert.Equal(k.CurrentSession, k.Session);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task PreviewInputWithoutMidiReachesServer()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false);
        await rig.OnlineAsync();
        rig.Engine.HandleInput(InputEvent.Press(56));
        await Wait.AssertAsync(() => rig.Server.Keys.Count >= 1, "preview key");
        Assert.Equal(rig.Server.Keys.First().CurrentSession, rig.Server.Keys.First().Session);
        Assert.False(rig.Engine.Status().ApcConnected);
        Assert.Equal(ModelSource.Virtual, rig.Engine.Status().ModelSource);
        Assert.Equal(DeviceModel.Mk2, rig.Engine.CurrentState!.Model);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task FaderMoveEndsOnTheLastValue()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false);
        await rig.OnlineAsync();
        rig.Engine.HandleInput(InputEvent.Fader(49, 30));
        rig.Engine.HandleInput(InputEvent.Fader(49, 31));
        rig.Engine.HandleInput(InputEvent.Fader(49, 32));
        await Wait.AssertAsync(() => rig.Server.ReceivedJson.Any(j => j.TryGetProperty("faderValue", out var v) && v.GetDouble() == FaderCurve.ValueFor(32)),
            "last fader value flushed");
        Assert.Equal(32, rig.Engine.CurrentState!.FaderPositions[1]);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ApplySettingsChangesLayoutAndPollRange()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false);
        await rig.OnlineAsync();
        await Wait.AssertAsync(() => rig.Server.PlaybackRequests.Any(p => p.StartIndex == 100 && p.Type == 3), "wing 1 poll");
        rig.Engine.ApplySettings(rig.Engine.Settings with { Layout = LayoutPreset.Wing3 });
        await Wait.AssertAsync(() => rig.Server.PlaybackRequests.Any(p => p.StartIndex == 130 && p.Type == 3), "wing 3 button poll");
        await Wait.AssertAsync(() => rig.Server.PlaybackRequests.Any(p => p.StartIndex == 15 && p.Type == 2), "wing 3 fader poll");
        Assert.Equal(LayoutPreset.Wing3, rig.Engine.Settings.Layout);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ChangedCredentialsReconnect()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false);
        await rig.OnlineAsync();
        rig.Engine.ApplySettings(rig.Engine.Settings with { User = "other" });
        await Wait.AssertAsync(() => rig.Server.Logins >= 2, "login with new credentials", 8000);
        Assert.Contains(rig.Server.ReceivedJson, j => j.TryGetProperty("username", out var u) && u.GetString() == "other");
        lock (rig.Log) Assert.Contains(rig.Log, l => l.Contains("Verbindungsdaten geändert"));
    }

    [Fact(Skip = Bug.Poll)]
    public async Task DisposeTurnsAllLedsOff()
    {
        var rig = new Rig();
        await rig.StartAsync();
        await rig.OnlineAsync();
        await Wait.AssertAsync(() => rig.Engine.CurrentState?.Led(16).Rgb == "#FF5400" && rig.Midi.Opened.Count == 1, "colors shown, device open", 8000);
        var conn = rig.Midi.Last;
        await rig.DisposeAsync();
        var tail = conn.Sent.TakeLast(80).ToList();
        Assert.All(tail, m => Assert.Equal(new byte[] { 0x90, m[1], 0 }, m));
        Assert.Equal(80, tail.Select(m => (int)m[1]).Distinct().Count());
        Assert.True(conn.Disposed);
    }

    [Fact(Skip = Bug.Poll)]
    public async Task ServerGoneTurnsPadsOffButKeepsSceneLeds()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false);
        await rig.OnlineAsync();
        await Wait.AssertAsync(() => rig.Engine.CurrentState?.Led(16).Rgb == "#FF5400", "colors shown", 8000);
        await rig.Server.StopAsync();
        await Wait.AssertAsync(() => rig.Engine.Status().MaState != MaState.Online, "offline");
        Assert.Equal(LedCommand.Off, rig.Engine.CurrentState!.Led(16));
        Assert.Equal(new LedCommand(1), rig.Engine.CurrentState.Led(112));
    }

    // ---- no network needed ----

    [Fact]
    public async Task IdentityReplyChangesModelAndRepaintsWithNoteOns()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "device");
        Assert.Equal(DeviceModel.Mk2, rig.Engine.Status().Model);
        rig.Midi.Last.Raise(Identity.Mk1);
        await Wait.AssertAsync(() => rig.Engine.Status().Model == DeviceModel.Mk1, "model switched");
        Assert.Equal(ModelSource.Identity, rig.Engine.Status().ModelSource);
        Assert.Equal(DeviceModel.Mk1, rig.Engine.CurrentState!.Model);
        Assert.True(rig.Midi.Last.NoteOnCount > 0);
    }

    [Fact]
    public async Task ForcedDeviceFromSettingsWinsOverDetection()
    {
        await using var rig = new Rig();
        await rig.StartAsync(tweak: s => s with { Device = DeviceChoice.Mk1 });
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "device");
        Assert.Equal(DeviceModel.Mk1, rig.Engine.Status().Model);
        Assert.Equal(ModelSource.Settings, rig.Engine.Status().ModelSource);
        rig.Engine.ApplySettings(rig.Engine.Settings with { Device = DeviceChoice.Mk2 });
        Assert.Equal(DeviceModel.Mk2, rig.Engine.Status().Model);
        rig.Engine.ApplySettings(rig.Engine.Settings with { Device = DeviceChoice.Auto });
        Assert.Equal(DeviceModel.Mk2, rig.Engine.Status().Model); // detected from the port name
    }

    [Fact]
    public async Task UnplugAndReplugIsHandledAndRepaints()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "device");
        rig.Midi.Unplug();
        rig.Jump(TimeSpan.FromSeconds(3));
        await Wait.AssertAsync(() => !rig.Engine.Status().ApcConnected, "unplug noticed");
        rig.Midi.Plug();
        rig.Jump(TimeSpan.FromSeconds(3));
        await Wait.AssertAsync(() => rig.Engine.Status().ApcConnected && rig.Midi.Opened.Count == 2, "replug noticed");
        await Wait.AssertAsync(() => rig.Midi.Last.NoteOnCount + rig.Midi.Last.SysexRgbCount >= 64, "repainted");
    }

    [Fact]
    public async Task StatusLineIsLoggedPeriodically()
    {
        await using var rig = new Rig();
        await rig.StartAsync();
        await Wait.AssertAsync(() => rig.Midi.Opened.Count == 1, "first tick done");
        await Task.Delay(200);
        rig.Jump(TimeSpan.FromMinutes(6));
        await Wait.AssertAsync(() => { lock (rig.Log) return rig.Log.Any(l => l.StartsWith("[Status]")); }, "status line", 3000);
    }

    [Fact]
    public async Task InputWhileOfflineDoesNotThrowAndUpdatesPageLeds()
    {
        await using var rig = new Rig();
        await rig.StartAsync(withMidi: false, tweak: s => s with { MaPort = 1 });
        rig.Engine.HandleInput(InputEvent.Press(114)); // scene button 3
        Assert.Equal(2, rig.Engine.Status().ButtonPage);
        Assert.Equal(new LedCommand(1), rig.Engine.CurrentState!.Led(114));
        Assert.Equal(LedCommand.Off, rig.Engine.CurrentState.Led(112));
        rig.Engine.HandleInput(InputEvent.Fader(48, 100));
        Assert.Equal(100, rig.Engine.CurrentState.FaderPositions[0]);
    }

    [Fact]
    public void ErrorReporterSwallowsHandlerExceptions()
    {
        Exception? seen = null;
        ErrorReporter.Handler = (e, _) => seen = e;
        ErrorReporter.Capture(new InvalidOperationException("x"), "t");
        Assert.NotNull(seen);
        ErrorReporter.Handler = (_, _) => throw new Exception("handler broke");
        ErrorReporter.Capture(new InvalidOperationException("x"), "t");
        ErrorReporter.Handler = null;
        ErrorReporter.Capture(new InvalidOperationException("x"), "t");
    }

    [Fact]
    public void AppSettingsNormalizeAndUrl()
    {
        var s = new AppSettings { MaHost = "  ", MaPort = 0, User = "", Brightness = 99, MidiPort = " x ", Password = null! }.Normalized();
        Assert.Equal("127.0.0.1", s.MaHost);
        Assert.Equal(80, s.MaPort);
        Assert.Equal("apcmini", s.User);
        Assert.Equal(6, s.Brightness);
        Assert.Equal("x", s.MidiPort);
        Assert.Equal("", s.Password);
        Assert.Equal("ws://127.0.0.1:80/?ma=1", s.MaUrl);
        Assert.Equal(0, (new AppSettings { Brightness = -4 }).Normalized().Brightness);
    }
}
