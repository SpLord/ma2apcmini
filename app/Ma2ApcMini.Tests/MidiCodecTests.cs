using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Tests;

public class MidiCodecTests
{
    [Fact]
    public void PadRgbMatchesJsSetPadColorHex()
    {
        // JS: F0 47 7F 4F 24 00 08 pad pad rH rL gH gL bH bL F7
        Assert.Equal(
            new byte[] { 0xF0, 0x47, 0x7F, 0x4F, 0x24, 0x00, 0x08, 5, 5, 0x01, 0x7F, 0x00, 0x00, 0x00, 0x00, 0xF7 },
            MidiCodec.PadRgb(5, "#FF0000"));
        Assert.Equal(
            new byte[] { 0xF0, 0x47, 0x7F, 0x4F, 0x24, 0x00, 0x08, 63, 63, 0x00, 0x00, 0x01, 0x7F, 0x00, 0x40, 0xF7 },
            MidiCodec.PadRgb(63, "#00FF40"));
    }

    [Fact]
    public void NoteOnIncludesChannel()
    {
        Assert.Equal(new byte[] { 0x90, 10, 21 }, MidiCodec.NoteOn(10, 21));
        Assert.Equal(new byte[] { 0x96, 10, 21 }, MidiCodec.NoteOn(10, 21, 6));
        Assert.Equal(new byte[] { 0x98, 1, 127 }, MidiCodec.NoteOn(1, 127, 8));
    }

    [Fact]
    public void EncodePicksRgbOrNote()
    {
        Assert.Equal(MidiCodec.NoteOn(3, 5, 2), MidiCodec.Encode(3, new LedCommand(5, 2)));
        Assert.Equal(MidiCodec.PadRgb(3, "#112233"), MidiCodec.Encode(3, LedCommand.FromRgb("#112233")));
        Assert.True(LedCommand.FromRgb("#000000").IsRgb);
        Assert.False(LedCommand.Off.IsRgb);
    }

    [Fact]
    public void DecodeKinds()
    {
        Assert.Equal(InputEvent.Press(20), MidiCodec.Decode([0x90, 20, 127]));
        Assert.Equal(InputEvent.Release(20), MidiCodec.Decode([0x90, 20, 0]));
        Assert.Equal(InputEvent.Release(20), MidiCodec.Decode([0x80, 20, 64]));
        Assert.Equal(InputEvent.Fader(48, 99), MidiCodec.Decode([0xB0, 48, 99]));
        Assert.Equal(InputKind.Press, MidiCodec.Decode([0x93, 1, 1])!.Value.Kind); // any channel
        Assert.Null(MidiCodec.Decode([0x90, 20]));
        Assert.Null(MidiCodec.Decode([]));
        Assert.Null(MidiCodec.Decode([0xE0, 1, 2]));
        Assert.Null(MidiCodec.Decode([0xF0, 0x7E, 0x00, 0x06, 0x02, 0xF7]));
    }

    [Fact]
    public void FaderEventClampsValue() => Assert.Equal(127, InputEvent.Fader(48, 999).Value);

    [Fact]
    public void ModelFromIdentity()
    {
        Assert.Equal(DeviceModel.Mk2, MidiCodec.ModelFromIdentity([0xF0, 0x7E, 0x00, 0x06, 0x02, 0x47, 0x4F, 0x00, 0xF7]));
        Assert.Equal(DeviceModel.Mk1, MidiCodec.ModelFromIdentity([0xF0, 0x7E, 0x00, 0x06, 0x02, 0x47, 0x28, 0x00, 0xF7]));
        Assert.Null(MidiCodec.ModelFromIdentity([0xF0, 0x7E, 0x00, 0x06, 0x02, 0x41, 0x4F, 0x00, 0xF7]));
        Assert.Null(MidiCodec.ModelFromIdentity([0xF0, 0x7E, 0x00, 0x06, 0x02, 0x47, 0x11, 0x00, 0xF7]));
        Assert.Null(MidiCodec.ModelFromIdentity([0xF0, 0x7E, 0x00, 0x06, 0x02]));
        Assert.Null(MidiCodec.ModelFromIdentity([0x90, 1, 1]));
        Assert.True(MidiCodec.IsIdentityReply([0xF0, 0x7E, 0x00, 0x06, 0x02, 0x41]));
        Assert.False(MidiCodec.IsIdentityReply([0xF0, 0x7E, 0x00, 0x06, 0x01, 0xF7]));
    }
}

public class PortMatcherTests
{
    [Fact]
    public void PrefersControlPortOverNotesAndAliases()
    {
        string[] ports = ["Midi Through", "APC mini mk2 Notes", "MIDIIN2 (APC mini mk2)", "APC mini mk2 Control"];
        var m = PortMatcher.Find(ports, ports, "");
        Assert.NotNull(m);
        Assert.Equal("APC mini mk2 Control", m.Input);
        Assert.Equal("APC mini mk2 Control", m.Output);
        Assert.Equal(DeviceModel.Mk2, m.ModelByName);
    }

    [Fact]
    public void WindowsAliasLosesAgainstPlainName()
    {
        string[] ports = ["MIDIIN2 (APC mini mk2)", "APC mini mk2"];
        Assert.Equal("APC mini mk2", PortMatcher.Find(ports, ports, "")!.Input);
    }

    [Fact]
    public void Mk1Detected()
    {
        string[] ports = ["APC MINI"];
        var m = PortMatcher.Find(ports, ports, "");
        Assert.Equal(DeviceModel.Mk1, m!.ModelByName);
    }

    [Fact]
    public void PreferredExactNameIsRespected()
    {
        string[] ports = ["APC mini mk2 Control", "APC mini mk2 Notes"];
        var m = PortMatcher.Find(ports, ports, "apc mini mk2 notes");
        Assert.Equal("APC mini mk2 Notes", m!.Input);
        Assert.Null(PortMatcher.Find(ports, ports, "Nonexistent"));
    }

    [Fact]
    public void NoApcMeansNull()
    {
        string[] ports = ["Midi Through", "Other Synth"];
        Assert.Null(PortMatcher.Find(ports, ports, ""));
        Assert.Null(PortMatcher.Find([], [], ""));
    }

    [Fact]
    public void OutputMustMatchInputModel()
    {
        Assert.Null(PortMatcher.Find(["APC mini mk2 Control"], ["APC MINI"], ""));
        var m = PortMatcher.Find(["APC mini mk2 Control", "APC MINI"], ["APC MINI", "APC mini mk2 Control"], "");
        Assert.Equal("APC mini mk2 Control", m!.Output);
    }

    [Fact]
    public void ModelFromName()
    {
        Assert.Null(PortMatcher.ModelFromName("Foo"));
        Assert.Equal(DeviceModel.Mk1, PortMatcher.ModelFromName("APCMINI"));
    }
}
