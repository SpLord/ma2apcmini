using System.Text.Json;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Tests;

public class InputRouterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private const int Session = 42;

    private static InputRouter Make(Layout layout, AppSettings? s = null, DeviceProfile? p = null)
    {
        s ??= new AppSettings();
        return new InputRouter(new PadMap(layout, p ?? DeviceProfile.Mk2), s);
    }

    private static List<JsonElement> Run(List<Func<int, string>> requests) =>
        requests.Select(r => T.Json(r(Session))).ToList();

    private static List<JsonElement> Do(InputRouter r, InputEvent e, DateTimeOffset? now = null) => Run(r.Handle(e, now ?? T0));

    private static JsonElement Single(List<JsonElement> l)
    {
        Assert.Single(l);
        return l[0];
    }

    private static void AssertButton(JsonElement j, int exec, int page, int buttonId, bool pressed)
    {
        Assert.Equal("playbacks_userInput", j.GetProperty("requestType").GetString());
        Assert.Equal(0, j.GetProperty("type").GetInt32());
        Assert.Equal(exec, j.GetProperty("execIndex").GetInt32());
        Assert.Equal(page, j.GetProperty("pageIndex").GetInt32());
        Assert.Equal(buttonId, j.GetProperty("buttonId").GetInt32());
        Assert.Equal(pressed, j.GetProperty("pressed").GetBoolean());
        Assert.Equal(Session, j.GetProperty("session").GetInt32());
    }

    private static string Cmd(JsonElement j)
    {
        Assert.Equal("command", j.GetProperty("requestType").GetString());
        return j.GetProperty("command").GetString()!;
    }

    [Fact]
    public void PadPressAndRelease()
    {
        var r = Make(Layout.Wing1);
        AssertButton(Single(Do(r, InputEvent.Press(16))), 175, 0, 0, true);
        AssertButton(Single(Do(r, InputEvent.Release(16))), 175, 0, 0, false);
        AssertButton(Single(Do(r, InputEvent.Press(3))), 3, 0, 1, true);   // fader exec button 1
        AssertButton(Single(Do(r, InputEvent.Press(9))), 1, 0, 2, true);   // button 2
        AssertButton(Single(Do(r, InputEvent.Press(102))), 2, 0, 0, true); // track = main button
    }

    [Fact]
    public void UnmappedNotesDoNothing()
    {
        var r = Make(Layout.Wing1);
        Assert.Empty(Do(r, InputEvent.Press(127)));
        Assert.Empty(Do(r, InputEvent.Release(120)));
        Assert.Empty(Do(r, InputEvent.Release(112))); // scene release
    }

    [Fact]
    public void ButtonPageModeSetsButtonPageOnly()
    {
        var r = Make(Layout.Wing1, new AppSettings { PageSelect = PageSelectMode.ButtonPage });
        Assert.Equal("ButtonPage 3", Cmd(Single(Do(r, InputEvent.Press(114)))));
        Assert.Equal(2, r.ButtonPage);
        Assert.Equal(0, r.FaderPage);
        // requests use the page at press time
        AssertButton(Single(Do(r, InputEvent.Press(16))), 175, 2, 0, true);
        AssertButton(Single(Do(r, InputEvent.Press(3))), 3, 0, 1, true);
    }

    [Fact]
    public void ButtonPageModeWithoutControlDeskPageSendsNothing()
    {
        var r = Make(Layout.Wing1, new AppSettings { PageSelect = PageSelectMode.ButtonPage, ControlDeskPage = false });
        Assert.Empty(Do(r, InputEvent.Press(115)));
        Assert.Equal(3, r.ButtonPage);
    }

    [Fact]
    public void ButtonAndFaderPageMode()
    {
        var r = Make(Layout.Wing1, new AppSettings { PageSelect = PageSelectMode.ButtonAndFaderPage });
        Assert.Equal("Page 5", Cmd(Single(Do(r, InputEvent.Press(116)))));
        Assert.Equal((4, 4), (r.ButtonPage, r.FaderPage));
        AssertButton(Single(Do(r, InputEvent.Press(3))), 3, 4, 1, true);
        var f = Single(Do(r, InputEvent.Fader(49, 127)));
        Assert.Equal(4, f.GetProperty("pageIndex").GetInt32());
        // release of the scene key does nothing
        Assert.Empty(Do(r, InputEvent.Release(116)));
    }

    [Fact]
    public void PageSelectOffIgnoresSceneKeys()
    {
        var r = Make(Layout.Wing1, new AppSettings { PageSelect = PageSelectMode.Off });
        Assert.Empty(Do(r, InputEvent.Press(114)));
        Assert.Equal(0, r.ButtonPage);
    }

    [Fact]
    public void ShiftBlackoutOnWing1()
    {
        var r = Make(Layout.Wing1);
        Do(r, InputEvent.Fader(56, 64)); // grand master to 0.39, then 0.40
        Assert.Equal("SpecialMaster 2.1 At 40", Cmd(Single(Do(r, InputEvent.Fader(56, 65), T0.AddSeconds(1)))));
        Assert.Equal("SpecialMaster 2.1 At 0", Cmd(Single(Do(r, InputEvent.Press(122), T0.AddSeconds(2)))));
        Assert.True(r.Blackout);
        // master moves during blackout do not send but are remembered
        Assert.Empty(Do(r, InputEvent.Fader(56, 100), T0.AddSeconds(3)));
        Assert.Equal("SpecialMaster 2.1 At 75", Cmd(Single(Do(r, InputEvent.Release(122), T0.AddSeconds(4)))));
        Assert.False(r.Blackout);
    }

    [Fact]
    public void ShiftBlackoutMk1UsesNote98()
    {
        var r = Make(Layout.Wing1, p: DeviceProfile.Mk1);
        Assert.Equal("SpecialMaster 2.1 At 0", Cmd(Single(Do(r, InputEvent.Press(98)))));
        Assert.Equal("SpecialMaster 2.1 At 100", Cmd(Single(Do(r, InputEvent.Release(98)))));
    }

    [Fact]
    public void Wing2ShiftLearnsSpeedMasterAndMasterIsSpeedMaster()
    {
        var r = Make(Layout.Wing2);
        Assert.Equal("Learn SpecialMaster 3.1", Cmd(Single(Do(r, InputEvent.Press(122)))));
        Assert.Empty(Do(r, InputEvent.Release(122)));
        Assert.Equal("SpecialMaster 3.1 At 225", Cmd(Single(Do(r, InputEvent.Fader(56, 127)))));
        Assert.Equal("SpecialMaster 3.1 At 0", Cmd(Single(Do(r, InputEvent.Fader(56, 0)))));
        var half = Cmd(Single(Do(r, InputEvent.Fader(56, 80), T0.AddSeconds(1))));
        Assert.Equal($"SpecialMaster 3.1 At {Core.Ma2.Ma2Requests.Number(FaderCurve.ValueFor(80) * 225)}", half);
        Assert.Equal("SpecialMaster 3.1 At 123.75", half); // 0.55 * 225
    }

    [Theory]
    [InlineData(LayoutPreset.FullGrid, 8)]
    [InlineData(LayoutPreset.FullGridFaders16, 23)]
    public void FullGridShiftAndMasterAreExecutor(LayoutPreset preset, int masterExec)
    {
        var r = Make(Layout.For(preset));
        AssertButton(Single(Do(r, InputEvent.Press(122))), masterExec, 0, 0, true);
        AssertButton(Single(Do(r, InputEvent.Release(122))), masterExec, 0, 0, false);
        var f = Single(Do(r, InputEvent.Fader(56, 127)));
        Assert.Equal("playbacks_userInput", f.GetProperty("requestType").GetString());
        Assert.Equal(1, f.GetProperty("type").GetInt32());
        Assert.Equal(masterExec, f.GetProperty("execIndex").GetInt32());
        Assert.Equal(1.0, f.GetProperty("faderValue").GetDouble());
    }

    [Fact]
    public void FullGridShiftUsesFaderPage()
    {
        var r = Make(Layout.FullGrid, new AppSettings { PageSelect = PageSelectMode.ButtonAndFaderPage });
        Do(r, InputEvent.Press(113));
        AssertButton(Single(Do(r, InputEvent.Press(122))), 8, 1, 0, true);
    }

    [Fact]
    public void FaderMapsToExecutorAndUpdatesPosition()
    {
        var r = Make(Layout.Wing2);
        var f = Single(Do(r, InputEvent.Fader(50, 127)));
        Assert.Equal(9, f.GetProperty("execIndex").GetInt32()); // base 7 + 2
        Assert.Equal(1.0, f.GetProperty("faderValue").GetDouble());
        Assert.Equal(127, r.FaderPositions[2]);
        Assert.Empty(Do(r, InputEvent.Fader(30, 5)));   // out of range cc
        Assert.Empty(Do(r, InputEvent.Fader(57, 5)));
    }

    [Fact]
    public void FaderThrottleAndFlush()
    {
        var r = Make(Layout.Wing1);
        Assert.Single(Do(r, InputEvent.Fader(48, 30), T0));
        Assert.Empty(Do(r, InputEvent.Fader(48, 40), T0.AddMilliseconds(10)));
        Assert.Empty(Do(r, InputEvent.Fader(48, 50), T0.AddMilliseconds(20)));
        Assert.Equal(50, r.FaderPositions[0]);
        Assert.Empty(Run(r.FlushFaders(T0.AddMilliseconds(30))));
        var flushed = Single(Run(r.FlushFaders(T0.AddMilliseconds(60))));
        Assert.Equal(FaderCurve.ValueFor(50), flushed.GetProperty("faderValue").GetDouble());
        Assert.Empty(Run(r.FlushFaders(T0.AddMilliseconds(200)))); // nothing pending any more
    }

    [Fact]
    public void ZeroAndFullAreAlwaysImmediate()
    {
        var r = Make(Layout.Wing1);
        Do(r, InputEvent.Fader(48, 30), T0);
        Assert.Equal(1.0, Single(Do(r, InputEvent.Fader(48, 127), T0.AddMilliseconds(1))).GetProperty("faderValue").GetDouble());
        Assert.Equal(0.0, Single(Do(r, InputEvent.Fader(48, 0), T0.AddMilliseconds(2))).GetProperty("faderValue").GetDouble());
    }

    [Fact]
    public void ImmediateSendClearsPending()
    {
        var r = Make(Layout.Wing1);
        Do(r, InputEvent.Fader(48, 30), T0);
        Do(r, InputEvent.Fader(48, 40), T0.AddMilliseconds(5));
        Do(r, InputEvent.Fader(48, 127), T0.AddMilliseconds(6));
        Assert.Empty(Run(r.FlushFaders(T0.AddSeconds(1))));
    }

    [Fact]
    public void ThrottleIsPerFader()
    {
        var r = Make(Layout.Wing1);
        Assert.Single(Do(r, InputEvent.Fader(48, 30), T0));
        Assert.Single(Do(r, InputEvent.Fader(49, 30), T0.AddMilliseconds(1)));
    }

    [Fact]
    public void ConfigureSwitchesLayoutAndSettings()
    {
        var r = Make(Layout.Wing1);
        r.Configure(new PadMap(Layout.Wing2, DeviceProfile.Mk2), new AppSettings());
        AssertButton(Single(Do(r, InputEvent.Press(16))), 182, 0, 0, true);
    }
}
