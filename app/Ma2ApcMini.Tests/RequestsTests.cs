using System.Text.Json;
using Ma2ApcMini.Core.Ma2;

namespace Ma2ApcMini.Tests;

public class RequestsTests
{
    private static JsonElement P(string s) => T.Json(s);

    [Fact]
    public void Md5OfRemote() => Assert.Equal("2c18e486683a3db1e645ad8523223b72", Ma2Requests.Md5Hex("remote"));

    [Fact]
    public void Login()
    {
        var j = P(Ma2Requests.Login("apcmini", "remote", 7));
        Assert.Equal("login", j.GetProperty("requestType").GetString());
        Assert.Equal("apcmini", j.GetProperty("username").GetString());
        Assert.Equal("2c18e486683a3db1e645ad8523223b72", j.GetProperty("password").GetString());
        Assert.Equal(7, j.GetProperty("session").GetInt32());
        Assert.Equal(10, j.GetProperty("maxRequests").GetInt32());
    }

    [Fact]
    public void SessionPing() => Assert.Equal(5, P(Ma2Requests.Session(5)).GetProperty("session").GetInt32());

    [Theory]
    [InlineData(3, 2)]
    [InlineData(2, 1)]
    public void Playbacks(int itemsType, int viewMode)
    {
        var j = P(Ma2Requests.Playbacks(100, 90, 4, itemsType, 9));
        Assert.Equal("playbacks", j.GetProperty("requestType").GetString());
        Assert.Equal(100, j.GetProperty("startIndex")[0].GetInt32());
        Assert.Equal(1, j.GetProperty("startIndex").GetArrayLength());
        Assert.Equal(90, j.GetProperty("itemsCount")[0].GetInt32());
        Assert.Equal(1, j.GetProperty("itemsCount").GetArrayLength());
        Assert.Equal(itemsType, j.GetProperty("itemsType")[0].GetInt32());
        Assert.Equal(1, j.GetProperty("itemsType").GetArrayLength());
        Assert.Equal(itemsType, j.GetProperty("view").GetInt32());
        Assert.Equal(viewMode, j.GetProperty("execButtonViewMode").GetInt32());
        Assert.Equal(0, j.GetProperty("buttonsViewMode").GetInt32());
        Assert.Equal(4, j.GetProperty("pageIndex").GetInt32());
        Assert.Equal(9, j.GetProperty("session").GetInt32());
        Assert.Equal(1, j.GetProperty("maxRequests").GetInt32());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Button(bool pressed)
    {
        var j = P(Ma2Requests.Button(101, 2, 1, pressed, 3));
        Assert.Equal("playbacks_userInput", j.GetProperty("requestType").GetString());
        Assert.Equal(101, j.GetProperty("execIndex").GetInt32());
        Assert.Equal(2, j.GetProperty("pageIndex").GetInt32());
        Assert.Equal(1, j.GetProperty("buttonId").GetInt32());
        Assert.Equal(pressed, j.GetProperty("pressed").GetBoolean());
        Assert.Equal(!pressed, j.GetProperty("released").GetBoolean());
        Assert.Equal(0, j.GetProperty("type").GetInt32());
        Assert.Equal("", j.GetProperty("cmdline").GetString());
        Assert.Equal(0, j.GetProperty("maxRequests").GetInt32());
    }

    [Fact]
    public void FaderCommandClose()
    {
        var f = P(Ma2Requests.Fader(4, 1, 0.5, 2));
        Assert.Equal(4, f.GetProperty("execIndex").GetInt32());
        Assert.Equal(0.5, f.GetProperty("faderValue").GetDouble());
        Assert.Equal(1, f.GetProperty("type").GetInt32());
        var c = P(Ma2Requests.Command("Page 3", 2));
        Assert.Equal("command", c.GetProperty("requestType").GetString());
        Assert.Equal("Page 3", c.GetProperty("command").GetString());
        var x = P(Ma2Requests.Close(2));
        Assert.Equal("close", x.GetProperty("requestType").GetString());
        Assert.Equal(2, x.GetProperty("session").GetInt32());
    }

    [Fact]
    public void NumberFormatting()
    {
        Assert.Equal("57", Ma2Requests.Number(57.0));
        Assert.Equal("112.5", Ma2Requests.Number(0.5 * 225));
        Assert.Equal("0", Ma2Requests.Number(0));
        Assert.Equal("100", Ma2Requests.Number(1.0 * 100));
    }
}
