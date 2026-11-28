using System.Text.Json;
using System.Text.Json.Serialization;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.App.Services;

/// <summary>Loads/saves the settings as JSON in the user's data folder.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static SettingsStore Default() => new(System.IO.Path.Combine(AppInfo.DataDir, "settings.json"));

    /// <summary>Separate file for --demo, so the demo desk's port never ends up in the real settings.</summary>
    public static SettingsStore Demo() => new(System.IO.Path.Combine(AppInfo.DataDir, "settings-demo.json"));

    public string Path { get; } = path;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(Path))
            {
                return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), Options) ?? new AppSettings()).Normalized();
            }
        }
        catch (Exception e)
        {
            // a broken file must not keep the app from starting; keep a copy for diagnosis
            try { File.Copy(Path, Path + ".broken", overwrite: true); } catch { }
            FileLog.Write("Einstellungen unlesbar, starte mit Standardwerten: " + e.Message);
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
        File.Move(tmp, Path, overwrite: true);
    }
}
