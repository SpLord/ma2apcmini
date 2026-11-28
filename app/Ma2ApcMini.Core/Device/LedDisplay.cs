namespace Ma2ApcMini.Core.Device;

public enum LedEffect
{
    Solid,
    Pulse,
    Blink,
}

/// <summary>How an LED looks: color at full brightness, brightness 0..1, effect.</summary>
public readonly record struct LedLook(string Color, double Brightness, LedEffect Effect)
{
    public static readonly LedLook Dark = new("#000000", 0, LedEffect.Solid);
    public bool IsLit => Brightness > 0 && Color != "#000000";
}

/// <summary>Emulates what the real APC mini shows for a given LED command.</summary>
public static class LedDisplay
{
    // mk2 channels 0-6: 10% … 100% brightness
    private static readonly double[] Mk2Brightness = [0.10, 0.25, 0.50, 0.65, 0.75, 0.90, 1.00];

    private const string Green = "#22E05A";
    private const string Red = "#FF3030";
    private const string Yellow = "#FFC21A";

    public static LedLook Look(DeviceProfile profile, int note, LedCommand led)
    {
        if (profile.IsTrack(note)) return SingleColor(led.Velocity, Red);
        if (profile.IsScene(note)) return SingleColor(led.Velocity, Green);
        if (!profile.IsPad(note)) return LedLook.Dark;
        return profile.Model == DeviceModel.Mk1 ? Mk1Pad(led.Velocity) : Mk2Pad(led);
    }

    private static LedLook SingleColor(int velocity, string color) => velocity switch
    {
        0 => LedLook.Dark,
        2 => new LedLook(color, 1, LedEffect.Blink),
        _ => new LedLook(color, 1, LedEffect.Solid),
    };

    private static LedLook Mk1Pad(int velocity) => velocity switch
    {
        1 => new LedLook(Green, 1, LedEffect.Solid),
        2 => new LedLook(Green, 1, LedEffect.Blink),
        3 => new LedLook(Red, 1, LedEffect.Solid),
        4 => new LedLook(Red, 1, LedEffect.Blink),
        5 => new LedLook(Yellow, 1, LedEffect.Solid),
        6 => new LedLook(Yellow, 1, LedEffect.Blink),
        _ => LedLook.Dark,
    };

    private static LedLook Mk2Pad(LedCommand led)
    {
        if (led.Rgb is { } rgb) return new LedLook(rgb, 1, LedEffect.Solid);
        if (led.Velocity == 0) return LedLook.Dark;
        var color = Palette.HexForVelocity(led.Velocity);
        return led.Channel switch
        {
            <= 6 and >= 0 => new LedLook(color, Mk2Brightness[led.Channel], LedEffect.Solid),
            <= 10 => new LedLook(color, 1, LedEffect.Pulse),
            _ => new LedLook(color, 1, LedEffect.Blink),
        };
    }
}
