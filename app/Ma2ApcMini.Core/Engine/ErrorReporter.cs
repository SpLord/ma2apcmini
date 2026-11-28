namespace Ma2ApcMini.Core.Engine;

/// <summary>Hook for crash reporting; the app wires it to Bugsink, Core stays free of the SDK.</summary>
public static class ErrorReporter
{
    public static Action<Exception, string>? Handler { get; set; }

    public static void Capture(Exception e, string where)
    {
        try { Handler?.Invoke(e, where); } catch { /* reporting must never break the app */ }
    }
}
