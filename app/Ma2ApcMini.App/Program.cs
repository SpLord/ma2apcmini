using Avalonia;
using Ma2ApcMini.App.Services;

namespace Ma2ApcMini.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var errors = ErrorTracking.Init();
        if (args.Contains("--bugsink-test"))
        {
            // sends one test error so the Bugsink connection can be checked after a release
            ErrorTracking.SendTestError();
            return 0;
        }
        using var single = SingleInstance.TryAcquire();
        if (single is null)
        {
            // already running: the tray icon of the first instance is the way back in
            FileLog.Write("ma2apcmini läuft schon, zweiter Start beendet");
            return 0;
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            FileLog.Write("Absturz: " + e.ExceptionObject);
            if (e.ExceptionObject is Exception ex) Core.Engine.ErrorReporter.Capture(ex, "unhandled");
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            FileLog.Write("Unbeobachteter Fehler: " + e.Exception);
            Core.Engine.ErrorReporter.Capture(e.Exception, "unobserved-task");
            e.SetObserved();
        };
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // used by the designer, too
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
