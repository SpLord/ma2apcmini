using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Mapping;

namespace Ma2ApcMini.Tests;

/// <summary>Compares PadMap with the `buttons` arrays of the original Node scripts.</summary>
public class PadMapTests
{
    private static int[] Row(int start) => Enumerable.Range(start, 8).ToArray();
    private static int[] Join(params int[][] rows) => rows.SelectMany(r => r).ToArray();

    // ma2apcmini_mk2.js wing 1 (identical in ma2apcmini.js)
    private static readonly int[] JsWing1 = Join(Row(0), Row(0), Row(175), Row(160), Row(145), Row(130), Row(115), Row(100));
    // wing 2
    private static readonly int[] JsWing2 = Join(Row(7), Row(7), Row(182), Row(167), Row(152), Row(137), Row(122), Row(107));
    // ma2apcmini.js (mk1) wing 3
    private static readonly int[] JsWing3Mk1 = Join(Row(15), Row(15), Row(180), Row(170), Row(160), Row(150), Row(140), Row(130));
    // ma2apcmini_mk2.js wing 3 = full grid
    private static readonly int[] JsFullGrid = Join(Row(170), Row(160), Row(150), Row(140), Row(130), Row(120), Row(110), Row(100));

    public static IEnumerable<object[]> Devices() =>
        [[DeviceProfile.Mk1], [DeviceProfile.Mk2]];

    [Theory, MemberData(nameof(Devices))]
    public void Wing1AndWing2MatchJs(DeviceProfile p)
    {
        AssertFaderRowLayout(Layout.Wing1, p, JsWing1);
        AssertFaderRowLayout(Layout.Wing2, p, JsWing2);
    }

    [Theory, MemberData(nameof(Devices))]
    public void Wing3MatchesMk1Js(DeviceProfile p) => AssertFaderRowLayout(Layout.Wing3, p, JsWing3Mk1);

    private static void AssertFaderRowLayout(Layout layout, DeviceProfile p, int[] buttons)
    {
        var map = new PadMap(layout, p);
        for (var note = 0; note < 64; note++)
        {
            var c = map.Resolve(note);
            if (note < 8) Assert.Equal((ControlKind.FaderExecButton, buttons[note], 1), (c.Kind, c.Exec, c.ButtonId));
            else if (note < 16) Assert.Equal((ControlKind.FaderExecButton, buttons[note], 2), (c.Kind, c.Exec, c.ButtonId));
            else Assert.Equal((ControlKind.ExecButton, buttons[note]), (c.Kind, c.Exec));
        }
        for (var i = 0; i < 8; i++)
        {
            var c = map.Resolve(p.TrackBase + i);
            Assert.Equal((ControlKind.FaderMainButton, buttons[i]), (c.Kind, c.Exec));
        }
    }

    [Theory, MemberData(nameof(Devices))]
    public void FullGridsMatchJs(DeviceProfile p)
    {
        foreach (var (layout, trackOffset) in new[] { (Layout.FullGrid, 0), (Layout.FullGridFaders16, 15) })
        {
            var map = new PadMap(layout, p);
            for (var note = 0; note < 64; note++)
            {
                var c = map.Resolve(note);
                Assert.Equal((ControlKind.ExecButton, JsFullGrid[note]), (c.Kind, c.Exec));
            }
            for (var i = 0; i < 8; i++)
            {
                var c = map.Resolve(p.TrackBase + i);
                Assert.Equal((ControlKind.FaderMainButton, i + trackOffset), (c.Kind, c.Exec));
            }
        }
    }

    [Theory, MemberData(nameof(Devices))]
    public void SceneButtonsAreSelectPageAndShiftIsShift(DeviceProfile p)
    {
        foreach (var layout in Layout.All)
        {
            var map = new PadMap(layout, p);
            for (var i = 0; i < 8; i++)
            {
                var c = map.Resolve(p.SceneBase + i);
                Assert.Equal((ControlKind.PageSelect, i), (c.Kind, c.Page));
            }
            Assert.Equal(ControlKind.Shift, map.Resolve(p.ShiftNote).Kind);
            Assert.Equal(ControlKind.None, map.Resolve(127).Kind);
            Assert.Equal(ControlKind.None, map.Resolve(-1).Kind);
        }
    }

    [Fact]
    public void KnownNotes()
    {
        Assert.Equal(100, DeviceProfile.Mk2.TrackBase);
        Assert.Equal(112, DeviceProfile.Mk2.SceneBase);
        Assert.Equal(122, DeviceProfile.Mk2.ShiftNote);
        Assert.Equal(64, DeviceProfile.Mk1.TrackBase);
        Assert.Equal(82, DeviceProfile.Mk1.SceneBase);
        Assert.Equal(98, DeviceProfile.Mk1.ShiftNote);
        Assert.Same(DeviceProfile.Mk1, DeviceProfile.For(DeviceModel.Mk1));
        Assert.Same(DeviceProfile.Mk2, DeviceProfile.For(DeviceModel.Mk2));
        Assert.Equal(80, DeviceProfile.Mk2.LedNotes().Count());
    }

    [Fact]
    public void FaderExecAndLayoutLookup()
    {
        var map = new PadMap(Layout.Wing2, DeviceProfile.Mk2);
        Assert.Equal(7, map.FaderExec(48));
        Assert.Equal(14, map.FaderExec(55));
        Assert.Equal(Layout.Wing3, Layout.For(LayoutPreset.Wing3));
        Assert.Equal(5, Layout.All.Count);
        Assert.True(Layout.Wing1.HasFaderButtonRows);
        Assert.False(Layout.FullGrid.HasFaderButtonRows);
    }
}
