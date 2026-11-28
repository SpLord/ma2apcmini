using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Core.Mapping;

public enum ControlKind
{
    None,
    /// <summary>Pad bound to a button executor (button page).</summary>
    ExecButton,
    /// <summary>Pad in the two bottom rows: button 1 or 2 of a fader executor (fader page).</summary>
    FaderExecButton,
    /// <summary>Track button under a fader: main button of the fader executor (fader page).</summary>
    FaderMainButton,
    PageSelect,
    Shift,
}

/// <summary>What a note does. ButtonId follows the web remote: 0 = main button, 1/2 = extra buttons.</summary>
public readonly record struct Control(ControlKind Kind, int Exec = -1, int ButtonId = 0, int Page = -1);

/// <summary>Resolves notes of a device into executor bindings for a layout.</summary>
public sealed class PadMap(Layout layout, DeviceProfile profile)
{
    public Layout Layout { get; } = layout;
    public DeviceProfile Profile { get; } = profile;

    public Control Resolve(int note)
    {
        if (Profile.IsPad(note))
        {
            var row = note / DeviceProfile.ButtonsPerRow; // 0 = bottom row
            var col = note % DeviceProfile.ButtonsPerRow;
            if (Layout.HasFaderButtonRows && row < 2)
            {
                // bottom row = button 1, second row = button 2 (as in ma2apcmini 2.x)
                return new Control(ControlKind.FaderExecButton, Layout.FaderBase + col, row == 0 ? 1 : 2);
            }
            var rowFromTop = 7 - row;
            return new Control(ControlKind.ExecButton, Layout.MatrixRows[rowFromTop] + col);
        }
        if (Profile.IsTrack(note))
        {
            return new Control(ControlKind.FaderMainButton, Layout.FaderBase + (note - Profile.TrackBase));
        }
        if (Profile.IsScene(note))
        {
            return new Control(ControlKind.PageSelect, Page: note - Profile.SceneBase);
        }
        if (note == Profile.ShiftNote)
        {
            return new Control(ControlKind.Shift);
        }
        return default;
    }

    /// <summary>Executor index of fader 1-8 (cc 48-55).</summary>
    public int FaderExec(int cc) => Layout.FaderBase + (cc - DeviceProfile.FaderCcBase);
}
