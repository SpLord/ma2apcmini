using Ma2ApcMini.Core.Ma2;

namespace Ma2ApcMini.Tests;

public class ParserTests
{
    private static string Item(int? exec, string? bdC = "#FFFF80", int run = 0, int combined = 1, string? textColor = null)
    {
        var parts = new List<string>();
        if (exec is { } e) parts.Add($"\"iExec\":{e}");
        if (bdC is not null) parts.Add($"\"bdC\":\"{bdC}\"");
        parts.Add($"\"isRun\":{run}");
        parts.Add($"\"combinedItems\":{combined}");
        if (textColor is not null) parts.Add($"\"i\":{{\"c\":\"{textColor}\"}}");
        return "{" + string.Join(",", parts) + "}";
    }

    private static string Resp(params string[][] blocks) =>
        "{\"itemGroups\":[{\"items\":[" + string.Join(",", blocks.Select(b => "[" + string.Join(",", b) + "]")) + "]}]}";

    private static Dictionary<int, ExecState> Parse(string json, int start) => PlaybacksParser.Parse(T.Json(json), start);

    [Fact]
    public void BlocksOfFiveFromStartIndex()
    {
        var r = Parse(Resp(
            [Item(100), Item(101), Item(102), Item(103), Item(104, "#FF0000", 1)],
            [Item(105), Item(106), Item(107), Item(108), Item(109)]), 100);
        Assert.Equal(10, r.Count);
        Assert.Equal(Enumerable.Range(100, 10), r.Keys.Order());
        Assert.True(r[104].IsRun);
        Assert.Equal("#FF0000", r[104].Color);
        Assert.False(r[103].IsRun);
    }

    [Fact]
    public void PositionWithoutIExecIsSequential()
    {
        var r = Parse(Resp([Item(null, "#00FF00"), Item(null, "#FF0000")]), 15);
        Assert.Equal("#00FF00", r[15].Color);
        Assert.Equal("#FF0000", r[16].Color);
    }

    [Fact]
    public void CombinedItemsCoverSeveralSlotsAndAreClampedToTheBlock()
    {
        var r = Parse(Resp(
            [Item(0, "#00FF00", combined: 3), Item(null, "#FF0000", combined: 2)],
            [Item(5, "#0000FF", combined: 9)]), 0);
        Assert.Equal("#00FF00", r[0].Color);
        Assert.Equal("#00FF00", r[2].Color);
        Assert.Equal("#FF0000", r[3].Color);
        Assert.Equal("#FF0000", r[4].Color);
        Assert.Equal("#0000FF", r[5].Color);
        Assert.Equal("#0000FF", r[9].Color);
        Assert.False(r.ContainsKey(10)); // clamped to block of five
        Assert.Equal(10, r.Count);
    }

    [Fact]
    public void IExecOverridesPositionOnlyInsideTheBlock()
    {
        var r = Parse(Resp([Item(2, "#00FF00"), Item(4, "#FF0000"), Item(99, "#0000FF")]), 0);
        Assert.Equal("#00FF00", r[2].Color);
        Assert.Equal("#FF0000", r[4].Color);
        Assert.False(r.ContainsKey(0));
        // iExec 99 is outside the block, so the item continues after the previous one (pos 5 = block end: dropped)
        Assert.False(r.ContainsKey(99));
        Assert.False(r.ContainsKey(5));
    }

    [Theory]
    [InlineData("#3D3D3D")]
    [InlineData("#404040")]
    [InlineData("#3d3d3d")]
    public void EmptyGrayBorderMeansEmpty(string bdC)
    {
        var s = Parse(Resp([Item(0, bdC)]), 0)[0];
        Assert.True(s.IsEmpty);
        Assert.False(s.IsRun);
    }

    [Fact]
    public void RunningIsNeverEmpty()
    {
        var s = Parse(Resp([Item(0, "#3D3D3D", run: 1)]), 0)[0];
        Assert.False(s.IsEmpty);
        Assert.True(s.IsRun);
    }

    [Fact]
    public void WithoutBorderColorBlackTextMeansEmpty()
    {
        Assert.True(Parse(Resp([Item(0, null, textColor: "#000000")]), 0)[0].IsEmpty);
        Assert.True(Parse(Resp([Item(0, null)]), 0)[0].IsEmpty);
        Assert.False(Parse(Resp([Item(0, null, textColor: "#FFFFFF")]), 0)[0].IsEmpty);
    }

    [Fact]
    public void ProgrammedWithoutAppearanceHasDefaultBorder()
    {
        var s = Parse(Resp([Item(0, "#FFFF80")]), 0)[0];
        Assert.False(s.IsEmpty);
        Assert.False(s.HasAppearance);
        var colored = Parse(Resp([Item(0, "#12AB34")]), 0)[0];
        Assert.True(colored.HasAppearance);
        Assert.Equal("#12AB34", colored.Color);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"itemGroups\":[]}")]
    [InlineData("{\"itemGroups\":5}")]
    [InlineData("{\"itemGroups\":[{}]}")]
    [InlineData("{\"itemGroups\":[{\"items\":\"x\"}]}")]
    [InlineData("{\"itemGroups\":[{\"items\":[5,\"a\",null,[1,2,\"x\"]]}]}")]
    public void MalformedInputGivesEmptyDictionary(string json)
    {
        var r = Parse(json, 0);
        Assert.Empty(r);
    }

    [Fact]
    public void StringTypedNumbersAreAccepted()
    {
        var r = Parse("{\"itemGroups\":[{\"items\":[[{\"iExec\":\"3\",\"bdC\":\"#00FF00\",\"isRun\":\"1\",\"combinedItems\":\"1\"}]]}]}", 0);
        Assert.True(r[3].IsRun);
    }

    [Fact]
    public void MissingStateIsEmpty() => Assert.True(ExecState.Missing.IsEmpty);
}

public class FaderCurveTests
{
    // copied from the JS faderValue array of ma2apcmini_mk2.js
    private static readonly double[] Js = [0, 0, 0, 0, 0.002, 0.006, 0.01, 0.014, 0.018, 0.022, 0.026, 0.03, 0.034, 0.038, 0.042, 0.046, 0.05, 0.053, 0.057, 0.061, 0.065, 0.069, 0.073, 0.077, 0.081, 0.085, 0.089, 0.093, 0.097, 0.1, 0.104, 0.108, 0.112, 0.116, 0.12, 0.124, 0.128, 0.132, 0.136, 0.14, 0.15, 0.16, 0.17, 0.18, 0.19, 0.2, 0.21, 0.22, 0.23, 0.24, 0.25, 0.26, 0.27, 0.28, 0.29, 0.3, 0.31, 0.32, 0.33, 0.34, 0.35, 0.36, 0.37, 0.38, 0.39, 0.4, 0.41, 0.42, 0.43, 0.44, 0.45, 0.46, 0.47, 0.48, 0.49, 0.5, 0.51, 0.52, 0.53, 0.54, 0.55, 0.56, 0.57, 0.58, 0.59, 0.6, 0.61, 0.62, 0.63, 0.64, 0.65, 0.66, 0.67, 0.68, 0.69, 0.7, 0.71, 0.72, 0.73, 0.74, 0.75, 0.76, 0.77, 0.78, 0.79, 0.8, 0.81, 0.82, 0.83, 0.84, 0.85, 0.86, 0.87, 0.88, 0.89, 0.9, 0.91, 0.92, 0.93, 0.94, 0.95, 0.96, 0.97, 0.98, 0.99, 1, 1, 1];

    [Fact]
    public void MatchesJsTableEverywhere()
    {
        Assert.Equal(128, Js.Length);
        for (var i = 0; i < 128; i++) Assert.Equal(Js[i], Ma2ApcMini.Core.Device.FaderCurve.ValueFor(i));
    }

    [Fact]
    public void KnownPointsAndClamping()
    {
        Assert.Equal(0, Ma2ApcMini.Core.Device.FaderCurve.ValueFor(0));
        Assert.Equal(1, Ma2ApcMini.Core.Device.FaderCurve.ValueFor(127));
        Assert.Equal(Js[64], Ma2ApcMini.Core.Device.FaderCurve.ValueFor(64));
        Assert.Equal(1, Ma2ApcMini.Core.Device.FaderCurve.ValueFor(500));
        Assert.Equal(0, Ma2ApcMini.Core.Device.FaderCurve.ValueFor(-5));
    }
}
