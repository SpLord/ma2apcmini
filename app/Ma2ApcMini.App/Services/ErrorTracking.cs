using Ma2ApcMini.Core.Engine;

namespace Ma2ApcMini.App.Services;

/// <summary>
/// Bugsink (Sentry protocol). The DSN comes from SENTRY_DSN or is baked into
/// release builds; without one the app runs without error reporting.
/// Only real errors are sent - a missing desk or device is not an error.
/// </summary>
public static class ErrorTracking
{
    public static IDisposable? Init()
    {
        var dsn = Environment.GetEnvironmentVariable("SENTRY_DSN") is { Length: > 0 } env ? env : AppInfo.Metadata("SentryDsn");
        if (string.IsNullOrWhiteSpace(dsn)) return null;

        var sdk = SentrySdk.Init(o =>
        {
            o.Dsn = dsn;
            o.Release = $"{AppInfo.Name}@{AppInfo.Version}";
            o.Environment = AppInfo.Version.Contains('-') ? "development" : "production";
            o.SendDefaultPii = false;
            o.AutoSessionTracking = false;
            o.IsGlobalModeEnabled = true;
            // the lighting PC is often offline: keep events until the network is back
            o.CacheDirectoryPath = Path.Combine(AppInfo.DataDir, "sentry");
        });
        ErrorReporter.Handler = (e, where) => SentrySdk.CaptureException(e, s => s.SetTag("where", where));
        return sdk;
    }

    public static void SendTestError()
    {
        try
        {
            throw new InvalidOperationException("Bugsink-Test aus ma2apcmini " + AppInfo.Display);
        }
        catch (Exception e)
        {
            SentrySdk.CaptureException(e, s => s.SetExtra("test", true));
        }
        SentrySdk.Flush(TimeSpan.FromSeconds(10));
    }
}
