using System.Text.Json;
using Ma2ApcMini.Core.Ma2;

namespace Ma2ApcMini.Tests;

internal static class Wait
{
    public static async Task<bool> UntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return true;
            await Task.Delay(10);
        }
        return condition();
    }

    public static async Task AssertAsync(Func<bool> condition, string what, int timeoutMs = 5000)
    {
        if (!await UntilAsync(condition, timeoutMs)) Assert.Fail("Timed out waiting for: " + what);
    }
}

internal static class T
{
    public static readonly Ma2Timings Fast = new(
        ConnectTimeout: TimeSpan.FromSeconds(1),
        LoginTimeout: TimeSpan.FromSeconds(1.5),
        PlaybacksTimeout: TimeSpan.FromSeconds(1),
        SilenceTimeout: TimeSpan.FromSeconds(1),
        Heartbeat: TimeSpan.FromMilliseconds(200),
        Poll: TimeSpan.FromMilliseconds(50),
        ReconnectBase: TimeSpan.FromMilliseconds(100),
        ReconnectMax: TimeSpan.FromMilliseconds(400),
        ReconnectSlow: TimeSpan.FromMilliseconds(300));

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

}

/// <summary>
/// Core bug that makes every test needing a logged-in Ma2Client fail: Ma2Client.cs (TickLoopAsync) reads
/// Channel.Reader.Count on a SingleReader channel, which throws NotSupportedException right after login.
/// Set to null once fixed to enable the affected tests.
/// </summary>
internal static class Bug
{
    public const string? Poll = null;
}
