namespace Ma2ApcMini.App.Services;

/// <summary>Append-only log file next to the settings, kept below ~2 MB (one old file is kept).</summary>
public static class FileLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppInfo.DataDir, "ma2apcmini.log");

    public static void Write(string message, DateTimeOffset? at = null)
    {
        var line = $"{(at ?? DateTimeOffset.Now):yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes) File.Move(FilePath, FilePath + ".1", overwrite: true);
                File.AppendAllText(FilePath, line);
            }
            catch
            {
                // logging must never take the app down
            }
        }
    }
}
