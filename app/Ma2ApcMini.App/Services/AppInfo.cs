using System.Reflection;

namespace Ma2ApcMini.App.Services;

public static class AppInfo
{
    public const string Name = "ma2apcmini";
    public const string BundleId = "de.mtc.ma2apcmini";

    private static readonly string Informational =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Semantic version, e.g. "3.0.0" or "3.0.0-dev".</summary>
    public static string Version => Informational.Split('+')[0];

    /// <summary>Short commit, if the build stamped one (InformationalVersion "3.0.0+abc1234…").</summary>
    public static string? Commit
    {
        get
        {
            var plus = Informational.IndexOf('+');
            if (plus < 0) return null;
            var sha = Informational[(plus + 1)..];
            return sha.Length > 7 ? sha[..7] : sha;
        }
    }

    public static string Display => Commit is { } c ? $"v{Version} · {c}" : $"v{Version}";

    public static string? Metadata(string key) =>
        typeof(AppInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } v ? v : null;

    /// <summary>Per-user data folder (%APPDATA%\ma2apcmini, ~/Library/Application Support/ma2apcmini).</summary>
    public static string DataDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
