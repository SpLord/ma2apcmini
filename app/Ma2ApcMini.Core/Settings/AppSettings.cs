using Ma2ApcMini.Core.Mapping;

namespace Ma2ApcMini.Core.Settings;

public enum PageSelectMode
{
    Off = 0,
    /// <summary>Scene buttons switch the executor-button page only.</summary>
    ButtonPage = 1,
    /// <summary>Scene buttons switch button page and fader page together.</summary>
    ButtonAndFaderPage = 2,
}

public enum ColorMode
{
    /// <summary>Two colors (programmed / running) from the color scheme.</summary>
    TwoColor = 0,
    /// <summary>Appearance color, nearest palette entry.</summary>
    Palette = 1,
    /// <summary>Appearance color as exact RGB.</summary>
    FullRgb = 2,
    /// <summary>Two colors for executors without appearance, exact RGB for the rest.</summary>
    Mixed = 3,
}

public enum ColorScheme
{
    AmberGreen = 0,
    GrayGreen = 1,
    BlueRed = 2,
}

public enum DeviceChoice
{
    Auto,
    Mk1,
    Mk2,
}

public sealed record AppSettings
{
    public string MaHost { get; init; } = "127.0.0.1";
    public int MaPort { get; init; } = 80;
    public string User { get; init; } = "apcmini";
    public string Password { get; init; } = "remote";
    public LayoutPreset Layout { get; init; } = LayoutPreset.Wing1;
    public PageSelectMode PageSelect { get; init; } = PageSelectMode.ButtonPage;
    /// <summary>Also switch the page on the desk (ButtonPage n / Page n) when a scene button is pressed.</summary>
    public bool ControlDeskPage { get; init; } = true;
    public ColorMode ColorMode { get; init; } = ColorMode.Mixed;
    public ColorScheme ColorScheme { get; init; } = ColorScheme.AmberGreen;
    /// <summary>Pad brightness 0-6 (mk2, two-color and palette modes).</summary>
    public int Brightness { get; init; } = 6;
    /// <summary>Running executors without appearance color blink/pulse.</summary>
    public bool Blink { get; init; }
    public DeviceChoice Device { get; init; } = DeviceChoice.Auto;
    /// <summary>Optional exact MIDI port name; empty = detect automatically.</summary>
    public string MidiPort { get; init; } = "";
    public bool StartMinimized { get; init; }
    public bool Autostart { get; init; }
    /// <summary>Use the built-in simulated desk instead of a real grandMA2 (to try everything without a desk).</summary>
    public bool DemoDesk { get; init; }
    /// <summary>Show executor numbers on the pads of the preview.</summary>
    public bool ShowLabels { get; init; } = true;

    public string MaUrl => $"ws://{MaHost.Trim()}:{MaPort}/?ma=1";

    public AppSettings Normalized() => this with
    {
        MaHost = string.IsNullOrWhiteSpace(MaHost) ? "127.0.0.1" : MaHost.Trim(),
        MaPort = MaPort is > 0 and < 65536 ? MaPort : 80,
        User = string.IsNullOrWhiteSpace(User) ? "apcmini" : User.Trim(),
        Password = Password ?? "",
        Brightness = Math.Clamp(Brightness, 0, 6),
        MidiPort = (MidiPort ?? "").Trim(),
    };
}
