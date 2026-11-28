namespace Ma2ApcMini.Core.Device;

public enum InputKind
{
    Press,
    Release,
    Fader,
}

/// <summary>A key press/release or fader move, from the real device or the on-screen preview.</summary>
public readonly record struct InputEvent(InputKind Kind, int Number, int Value = 0)
{
    public static InputEvent Press(int note) => new(InputKind.Press, note, 127);
    public static InputEvent Release(int note) => new(InputKind.Release, note);
    public static InputEvent Fader(int cc, int value) => new(InputKind.Fader, cc, Math.Clamp(value, 0, 127));
}

/// <summary>Raw MIDI bytes in and out of the APC mini.</summary>
public static class MidiCodec
{
    public const byte AkaiManufacturer = 0x47;
    public const byte Mk1ModelId = 0x28;
    public const byte Mk2ModelId = 0x4F;

    public static readonly byte[] IdentityRequest = [0xF0, 0x7E, 0x7F, 0x06, 0x01, 0xF7];

    public static byte[] NoteOn(int note, int velocity, int channel = 0) =>
        [(byte)(0x90 | (channel & 0x0F)), (byte)(note & 0x7F), (byte)(velocity & 0x7F)];

    /// <summary>mk2: set pad color as exact RGB (SysEx 0x24, one pad).</summary>
    public static byte[] PadRgb(int pad, string hex)
    {
        var (r, g, b) = Palette.ToRgb(hex);
        return
        [
            0xF0, AkaiManufacturer, 0x7F, Mk2ModelId, 0x24, 0x00, 0x08,
            (byte)pad, (byte)pad,
            (byte)((r >> 7) & 0x7F), (byte)(r & 0x7F),
            (byte)((g >> 7) & 0x7F), (byte)(g & 0x7F),
            (byte)((b >> 7) & 0x7F), (byte)(b & 0x7F),
            0xF7,
        ];
    }

    public static byte[] Encode(int note, LedCommand led) =>
        led.Rgb is { } hex ? PadRgb(note, hex) : NoteOn(note, led.Velocity, led.Channel);

    /// <summary>Note-on with velocity 0 counts as release, like most MIDI devices send it.</summary>
    public static InputEvent? Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length < 3) return null;
        var status = data[0] & 0xF0;
        int d1 = data[1], d2 = data[2];
        return status switch
        {
            0x90 when d2 > 0 => InputEvent.Press(d1),
            0x90 => InputEvent.Release(d1),
            0x80 => InputEvent.Release(d1),
            0xB0 => InputEvent.Fader(d1, d2),
            _ => null,
        };
    }

    public static bool IsIdentityReply(ReadOnlySpan<byte> data) =>
        data.Length >= 5 && data[0] == 0xF0 && data[1] == 0x7E && data[3] == 0x06 && data[4] == 0x02;

    /// <summary>Model from a Universal Identity Reply (F0 7E dev 06 02 47 model ...), if it is an APC mini.</summary>
    public static DeviceModel? ModelFromIdentity(ReadOnlySpan<byte> data)
    {
        if (!IsIdentityReply(data) || data.Length < 7 || data[5] != AkaiManufacturer) return null;
        return data[6] switch
        {
            Mk1ModelId => DeviceModel.Mk1,
            Mk2ModelId => DeviceModel.Mk2,
            _ => null,
        };
    }
}
