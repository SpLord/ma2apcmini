using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Tests;

public class LedRendererTests
{
    // Wing1: note 16 = button executor 175; note 0 = fader exec 0 button 1; note 8 = button 2; track 0 = fader exec 0
    private const int Pad = 16, Exec = 175;

    private static readonly ExecState Run = new("#FF0000", true, false);
    private static readonly ExecState Prog = new("#12AB34", false, false);
    private static readonly ExecState ProgNoAppearance = new(ExecState.NoAppearance, false, false);
    private static readonly ExecState RunNoAppearance = new(ExecState.NoAppearance, true, false);
    private static readonly ExecState Empty = new("#3D3D3D", false, true);

    private static Dictionary<int, LedCommand> Render(DeviceProfile p, AppSettings s,
        Dictionary<int, ExecState>? buttons = null, Dictionary<int, ExecState>? faders = null,
        int page = 0, bool blackout = false, int pulse = 5, bool online = true, Layout? layout = null)
    {
        var r = new LedRenderer(new PadMap(layout ?? Layout.Wing1, p), s);
        return r.Render(new LedInputs(buttons ?? new(), faders ?? new(), page, blackout, pulse, online));
    }

    private static LedCommand PadLed(DeviceProfile p, AppSettings s, ExecState st, int pulse = 5, bool blackout = false) =>
        Render(p, s, new() { [Exec] = st }, pulse: pulse, blackout: blackout)[Pad];

    // ---- mk1 ----
    [Fact]
    public void Mk1Matrix()
    {
        var s = new AppSettings();
        var p = DeviceProfile.Mk1;
        Assert.Equal(new LedCommand(1), PadLed(p, s, Run));
        Assert.Equal(new LedCommand(2), PadLed(p, s, Run, blackout: true));
        Assert.Equal(new LedCommand(0), PadLed(p, s, Empty));
        Assert.Equal(new LedCommand(5), PadLed(p, s, Prog));
        Assert.Equal(new LedCommand(0), Render(p, s)[Pad]); // missing = empty
    }

    [Fact]
    public void Mk1FaderRowsAndTrackButtons()
    {
        var s = new AppSettings();
        var p = DeviceProfile.Mk1;
        var led = Render(p, s, faders: new() { [0] = Run, [1] = Prog, [2] = Empty });
        Assert.Equal(new LedCommand(1), led[0]);   // button 1 row, running
        Assert.Equal(new LedCommand(3), led[8]);   // button 2 row: programmed (even if running)
        Assert.Equal(new LedCommand(3), led[1]);   // button 1, programmed not running
        Assert.Equal(new LedCommand(3), led[9]);
        Assert.Equal(new LedCommand(0), led[2]);
        Assert.Equal(new LedCommand(0), led[10]);
        Assert.Equal(new LedCommand(1), led[64]);  // track: run
        Assert.Equal(new LedCommand(0), led[65]);
        Assert.Equal(new LedCommand(2), Render(p, s, faders: new() { [0] = Run }, blackout: true)[64]);
        Assert.Equal(new LedCommand(2), Render(p, s, faders: new() { [0] = Run }, blackout: true)[0]);
    }

    [Fact]
    public void SceneLedsFollowPage()
    {
        foreach (var p in new[] { DeviceProfile.Mk1, DeviceProfile.Mk2 })
        {
            var led = Render(p, new AppSettings(), page: 3);
            for (var i = 0; i < 8; i++) Assert.Equal(new LedCommand(i == 3 ? 1 : 0), led[p.SceneBase + i]);
            var off = Render(p, new AppSettings { PageSelect = PageSelectMode.Off }, page: 3);
            for (var i = 0; i < 8; i++) Assert.Equal(LedCommand.Off, off[p.SceneBase + i]);
        }
    }

    [Fact]
    public void OfflineTurnsEverythingOffExceptScene()
    {
        foreach (var p in new[] { DeviceProfile.Mk1, DeviceProfile.Mk2 })
        {
            var led = Render(p, new AppSettings(), new() { [Exec] = Run }, new() { [0] = Run }, page: 2, online: false);
            foreach (var (note, cmd) in led)
            {
                if (p.IsScene(note)) Assert.Equal(new LedCommand(note - p.SceneBase == 2 ? 1 : 0), cmd);
                else Assert.Equal(LedCommand.Off, cmd);
            }
            Assert.Equal(80, led.Count);
        }
    }

    // ---- mk2 ----
    [Fact]
    public void Mk2TwoColor()
    {
        var p = DeviceProfile.Mk2;
        var s = new AppSettings { ColorMode = ColorMode.TwoColor, Brightness = 4 };
        Assert.Equal(new LedCommand(21, 4), PadLed(p, s, Run));
        Assert.Equal(new LedCommand(9, 4), PadLed(p, s, Prog));
        Assert.Equal(new LedCommand(0, 4), PadLed(p, s, Empty));
        Assert.Equal(new LedCommand(21, 8), PadLed(p, s with { Blink = true }, Run));
        Assert.Equal(new LedCommand(9, 4), PadLed(p, s with { Blink = true }, Prog));
    }

    [Theory]
    [InlineData(ColorScheme.AmberGreen, 9, 21)]
    [InlineData(ColorScheme.GrayGreen, 1, 21)]
    [InlineData(ColorScheme.BlueRed, 45, 5)]
    public void Mk2TwoColorSchemes(ColorScheme scheme, int off, int on)
    {
        var s = new AppSettings { ColorMode = ColorMode.TwoColor, ColorScheme = scheme, Brightness = 6 };
        Assert.Equal(new LedCommand(off, 6), PadLed(DeviceProfile.Mk2, s, Prog));
        Assert.Equal(new LedCommand(on, 6), PadLed(DeviceProfile.Mk2, s, Run));
    }

    [Fact]
    public void Mk2Palette()
    {
        var p = DeviceProfile.Mk2;
        var s = new AppSettings { ColorMode = ColorMode.Palette, Brightness = 3 };
        Assert.Equal(new LedCommand(Palette.ClosestVelocity("#12AB34"), 3), PadLed(p, s, Prog));
        Assert.Equal(new LedCommand(5, 8), PadLed(p, s, Run));
        Assert.Equal(new LedCommand(0, 3), PadLed(p, s, Empty));
    }

    [Fact]
    public void Mk2FullRgb()
    {
        var p = DeviceProfile.Mk2;
        var s = new AppSettings { ColorMode = ColorMode.FullRgb };
        Assert.Equal(LedCommand.FromRgb("#12AB34"), PadLed(p, s, Prog));
        Assert.Equal(LedCommand.FromRgb("#000000"), PadLed(p, s, Empty));
        Assert.Equal(LedCommand.FromRgb(Palette.Dim("#FF0000", 4)), PadLed(p, s, Run, pulse: 4));
    }

    [Fact]
    public void Mk2Mixed()
    {
        var p = DeviceProfile.Mk2;
        var s = new AppSettings { ColorMode = ColorMode.Mixed, Brightness = 6 };
        Assert.Equal(LedCommand.FromRgb("#FF5400"), PadLed(p, s, ProgNoAppearance));
        Assert.Equal(LedCommand.FromRgb("#000000"), PadLed(p, s, Empty));
        Assert.Equal(LedCommand.FromRgb("#12AB34"), PadLed(p, s, Prog));
        // running without appearance: dimmed green by brightness, or by pulse when blinking
        Assert.Equal(LedCommand.FromRgb(Palette.Dim("#00FF00", 6)), PadLed(p, s, RunNoAppearance, pulse: 2));
        Assert.Equal(LedCommand.FromRgb(Palette.Dim("#00FF00", 2)), PadLed(p, s with { Blink = true }, RunNoAppearance, pulse: 2));
        // running with appearance: appearance color dimmed with pulse
        Assert.Equal(LedCommand.FromRgb(Palette.Dim("#FF0000", 7)), PadLed(p, s, Run, pulse: 7));
        Assert.Equal(LedCommand.FromRgb("#FF0000"), PadLed(p, s, Run, pulse: 9));
    }

    [Fact]
    public void Mk2MixedColorSchemes()
    {
        var p = DeviceProfile.Mk2;
        var gray = new AppSettings { ColorScheme = ColorScheme.GrayGreen };
        Assert.Equal(LedCommand.FromRgb("#0F0F0F"), PadLed(p, gray, ProgNoAppearance));
        var blue = new AppSettings { ColorScheme = ColorScheme.BlueRed, Brightness = 6 };
        Assert.Equal(LedCommand.FromRgb("#0000FF"), PadLed(p, blue, ProgNoAppearance));
        Assert.Equal(LedCommand.FromRgb(Palette.Dim("#FF0000", 6)), PadLed(p, blue, RunNoAppearance));
    }

    [Fact]
    public void Mk2FaderPadsAndTrackButtons()
    {
        var p = DeviceProfile.Mk2;
        var s = new AppSettings { ColorMode = ColorMode.TwoColor, Brightness = 6 };
        var led = Render(p, s, faders: new() { [0] = Run, [1] = Prog });
        Assert.Equal(new LedCommand(21, 6), led[0]);
        Assert.Equal(new LedCommand(21, 6), led[8]); // mk2: both rows show the fader exec state
        Assert.Equal(new LedCommand(9, 6), led[1]);
        Assert.Equal(new LedCommand(1), led[100]);   // track: single color
        Assert.Equal(new LedCommand(0), led[101]);
    }

    [Fact]
    public void FullGridUsesButtonStatesForAllPads()
    {
        var s = new AppSettings { ColorMode = ColorMode.TwoColor };
        var led = Render(DeviceProfile.Mk2, s, new() { [170] = Run }, layout: Layout.FullGrid);
        Assert.Equal(21, led[0].Velocity);
        Assert.Equal(0, led[8].Velocity);
    }
}
