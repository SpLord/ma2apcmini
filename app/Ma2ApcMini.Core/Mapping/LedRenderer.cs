using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Core.Mapping;

/// <summary>Everything the LEDs depend on, at one point in time.</summary>
public sealed record LedInputs(
    IReadOnlyDictionary<int, ExecState> Buttons,
    IReadOnlyDictionary<int, ExecState> Faders,
    int PageIndex,
    bool Blackout,
    int PulseStep,
    bool Online);

/// <summary>Computes the LED of every control from executor states (ported from ma2apcmini 2.x).</summary>
public sealed class LedRenderer(PadMap map, AppSettings settings)
{
    // mk1 velocities
    private const int Mk1Green = 1;
    private const int Mk1Red = 3;
    private const int Mk1Yellow = 5;
    // mk2 channels: 0-6 brightness, 8 = pulsing
    private const int Mk2PulseChannel = 8;

    private readonly ColorSet _colors = ColorSet.For(settings.ColorScheme);

    public Dictionary<int, LedCommand> Render(LedInputs input)
    {
        var leds = new Dictionary<int, LedCommand>();
        var profile = map.Profile;
        foreach (var note in profile.LedNotes())
        {
            leds[note] = input.Online || profile.IsScene(note) ? RenderNote(note, input) : LedCommand.Off;
        }
        return leds;
    }

    private LedCommand RenderNote(int note, LedInputs input)
    {
        var control = map.Resolve(note);
        var mk1 = map.Profile.Model == DeviceModel.Mk1;
        switch (control.Kind)
        {
            case ControlKind.ExecButton:
                var state = Lookup(input.Buttons, control.Exec);
                return mk1 ? Mk1Matrix(state, input.Blackout) : Mk2Pad(state, input.PulseStep);
            case ControlKind.FaderExecButton:
                var fstate = Lookup(input.Faders, control.Exec);
                return mk1 ? Mk1FaderButton(fstate, control.ButtonId, input.Blackout) : Mk2Pad(fstate, input.PulseStep);
            case ControlKind.FaderMainButton:
                var run = Lookup(input.Faders, control.Exec).IsRun;
                // single-color LED: 1 = on, 2 = blink
                return new LedCommand(run ? (mk1 && input.Blackout ? 2 : 1) : 0);
            case ControlKind.PageSelect:
                var on = settings.PageSelect != PageSelectMode.Off && control.Page == input.PageIndex;
                return new LedCommand(on ? 1 : 0);
            default:
                return LedCommand.Off;
        }
    }

    private static ExecState Lookup(IReadOnlyDictionary<int, ExecState> states, int exec) =>
        states.TryGetValue(exec, out var s) ? s : ExecState.Missing;

    private static LedCommand Mk1Matrix(ExecState s, bool blackout)
    {
        if (s.IsRun) return new LedCommand(Mk1Green + (blackout ? 1 : 0));
        return new LedCommand(s.IsEmpty ? 0 : Mk1Yellow);
    }

    private static LedCommand Mk1FaderButton(ExecState s, int buttonId, bool blackout)
    {
        // lower row shows running (green), both rows show programmed (red)
        if (buttonId == 1 && s.IsRun) return new LedCommand(Mk1Green + (blackout ? 1 : 0));
        return new LedCommand(s.IsEmpty ? 0 : Mk1Red);
    }

    private LedCommand Mk2Pad(ExecState s, int pulseStep)
    {
        var brightness = settings.Brightness;
        switch (settings.ColorMode)
        {
            case ColorMode.TwoColor:
                var velocity = s.IsEmpty ? _colors.Empty : s.IsRun ? _colors.On : _colors.Off;
                var channel = settings.Blink && s.IsRun ? Mk2PulseChannel : brightness;
                return new LedCommand(velocity, channel);

            case ColorMode.Palette:
                return new LedCommand(Palette.ClosestVelocity(s.IsEmpty ? "#000000" : s.Color), s.IsRun ? Mk2PulseChannel : brightness);

            case ColorMode.FullRgb:
                var rgb = s.IsEmpty ? "#000000" : s.Color;
                return LedCommand.FromRgb(s.IsRun ? Palette.Dim(rgb, pulseStep) : rgb);

            default: // Mixed
                if (s.IsRun)
                {
                    if (!s.HasAppearance)
                    {
                        return LedCommand.FromRgb(Palette.Dim(_colors.OnHex, settings.Blink ? pulseStep : brightness));
                    }
                    return LedCommand.FromRgb(Palette.Dim(s.Color, pulseStep));
                }
                if (s.IsEmpty) return LedCommand.FromRgb(_colors.EmptyHex);
                return LedCommand.FromRgb(s.HasAppearance ? s.Color : _colors.OffHex);
        }
    }

    private sealed record ColorSet(int Empty, int Off, int On, string EmptyHex, string OffHex, string OnHex)
    {
        public static ColorSet For(ColorScheme scheme) => scheme switch
        {
            ColorScheme.GrayGreen => new(0, 1, 21, "#000000", "#0F0F0F", "#00FF00"),
            ColorScheme.BlueRed => new(0, 45, 5, "#000000", "#0000FF", "#FF0000"),
            _ => new(0, 9, 21, "#000000", "#FF5400", "#00FF00"),
        };
    }
}
