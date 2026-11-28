using System.Text.RegularExpressions;
using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Tests;

public class PaletteTests
{
    [Theory]
    [InlineData("#FF0000", 5)]
    [InlineData("#3D3D3D", 0)]
    [InlineData("#404040", 0)]
    [InlineData("#00FF00", 21)]
    [InlineData("#000000", 0)]
    [InlineData("#FE0101", 5)]   // near red
    [InlineData("#01FE00", 21)]  // near green
    public void ClosestVelocity(string hex, int velocity) => Assert.Equal(velocity, Palette.ClosestVelocity(hex));

    [Fact]
    public void HexForVelocity()
    {
        Assert.Equal("#00FF00", Palette.HexForVelocity(21));
        Assert.Equal("#000000", Palette.HexForVelocity(0));
        Assert.Equal("#FF0000", Palette.HexForVelocity(5));
        Assert.Equal("#000000", Palette.HexForVelocity(500));
        Assert.Equal("#000000", Palette.HexForVelocity(-1));
        // 67 is not in the table: still a valid color
        Assert.Matches(new Regex("^#[0-9A-F]{6}$"), Palette.HexForVelocity(67));
        for (var v = 0; v < 128; v++) Assert.Matches(new Regex("^#[0-9A-F]{6}$"), Palette.HexForVelocity(v));
    }

    [Fact]
    public void Dim()
    {
        Assert.Equal("#FF0000", Palette.Dim("#FF0000", 9));
        Assert.Equal("#000000", Palette.Dim("#FF0000", 0));
        Assert.Equal("#FF0000", Palette.Dim("#FF0000", 20));
        Assert.Equal("#8E0000", Palette.Dim("#FF0000", 5)); // 255*5/9 = 141.67 -> 142
    }

    [Theory]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("abc", "#AABBCC")]
    [InlineData(" #00ff7f ", "#00FF7F")]
    [InlineData("#12345", null)]
    [InlineData("#GGGGGG", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void NormalizeHex(string? input, string? expected) => Assert.Equal(expected, Palette.NormalizeHex(input));

    [Fact]
    public void RgbHelpers()
    {
        Assert.Equal((255, 0, 128), Palette.ToRgb("#FF0080"));
        Assert.Equal((0, 0, 0), Palette.ToRgb("garbage"));
        Assert.Equal("#0A0B0C", Palette.ToHex(10, 11, 12));
        Assert.Equal("#FF0000", Palette.ToHex(300, -4, 0));
    }
}
