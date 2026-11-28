using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Ma2ApcMini.Core.Ma2;

/// <summary>JSON messages of the grandMA2 web remote protocol.</summary>
public static class Ma2Requests
{
    public static string Session(int session) => Json(new { session });

    public static string Login(string user, string password, int session) => Json(new
    {
        requestType = "login",
        username = user,
        password = Md5Hex(password),
        session,
        maxRequests = 10,
    });

    /// <summary>itemsType 3 = button executors (view 3), 2 = fader executors (view 2).</summary>
    public static string Playbacks(int startIndex, int count, int page, int itemsType, int session) => Json(new
    {
        requestType = "playbacks",
        startIndex = new[] { startIndex },
        itemsCount = new[] { count },
        pageIndex = page,
        itemsType = new[] { itemsType },
        view = itemsType,
        execButtonViewMode = itemsType == 3 ? 2 : 1,
        buttonsViewMode = 0,
        session,
        maxRequests = 1,
    });

    public static string Button(int exec, int page, int buttonId, bool pressed, int session) => Json(new
    {
        requestType = "playbacks_userInput",
        cmdline = "",
        execIndex = exec,
        pageIndex = page,
        buttonId,
        pressed,
        released = !pressed,
        type = 0,
        session,
        maxRequests = 0,
    });

    public static string Fader(int exec, int page, double value, int session) => Json(new
    {
        requestType = "playbacks_userInput",
        execIndex = exec,
        pageIndex = page,
        faderValue = value,
        type = 1,
        session,
        maxRequests = 0,
    });

    public static string Command(string command, int session) => Json(new
    {
        command,
        session,
        requestType = "command",
        maxRequests = 0,
    });

    public static string Close(int session) => Json(new { requestType = "close", session, maxRequests = 0 });

    public static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Md5Hex(string text) =>
        Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Json<T>(T value) => JsonSerializer.Serialize(value);
}
