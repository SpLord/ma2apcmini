namespace Ma2ApcMini.Core.Device;

/// <summary>
/// What one LED should show, in the device's own terms: either a note-on
/// (velocity = color, channel = brightness/blink on the mk2) or, mk2 pads only,
/// an exact RGB color sent via SysEx. Both the real device and the on-screen
/// preview are driven from these values.
/// </summary>
public readonly record struct LedCommand(int Velocity, int Channel = 0, string? Rgb = null)
{
    public static readonly LedCommand Off = new(0);

    public static LedCommand FromRgb(string hex) => new(0, 0, hex);

    public bool IsRgb => Rgb is not null;
}

/// <summary>Immutable snapshot: note → LED, plus the nine fader positions.</summary>
public sealed record DeviceState(
    DeviceModel Model,
    IReadOnlyDictionary<int, LedCommand> Leds,
    IReadOnlyList<int> FaderPositions)
{
    public LedCommand Led(int note) => Leds.TryGetValue(note, out var c) ? c : LedCommand.Off;
}
