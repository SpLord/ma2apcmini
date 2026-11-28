using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Core.Engine;

/// <summary>
/// Turns key presses and fader moves into web remote requests (ported from
/// the onNoteOn/onNoteOff/onCc handlers of ma2apcmini 2.x). Not thread-safe;
/// the engine serializes calls.
/// </summary>
public sealed class InputRouter
{
    public static readonly TimeSpan FaderThrottle = TimeSpan.FromMilliseconds(50);

    private readonly Dictionary<int, DateTimeOffset> _faderSentAt = new();
    private readonly Dictionary<int, int> _faderPending = new();
    private PadMap _map;
    private AppSettings _settings;

    public InputRouter(PadMap map, AppSettings settings)
    {
        _map = map;
        _settings = settings;
    }

    public int ButtonPage { get; private set; }
    public int FaderPage { get; private set; }
    public bool Blackout { get; private set; }
    /// <summary>Last grand master value (0..1), restored when shift (blackout) is released.</summary>
    public double MasterValue { get; private set; } = 1.0;
    public int[] FaderPositions { get; } = new int[9];

    public void Configure(PadMap map, AppSettings settings)
    {
        _map = map;
        _settings = settings;
    }

    /// <summary>Requests to send for one input. Each request is built for the session id at send time.</summary>
    public List<Func<int, string>> Handle(InputEvent e, DateTimeOffset now)
    {
        var requests = new List<Func<int, string>>();
        switch (e.Kind)
        {
            case InputKind.Press:
            case InputKind.Release:
                HandleButton(e.Number, e.Kind == InputKind.Press, requests);
                break;
            case InputKind.Fader:
                HandleFader(e.Number, e.Value, now, requests);
                break;
        }
        return requests;
    }

    /// <summary>Sends the last value of faders that were throttled, so MA always ends on the final position.</summary>
    public List<Func<int, string>> FlushFaders(DateTimeOffset now)
    {
        var requests = new List<Func<int, string>>();
        foreach (var (cc, value) in _faderPending.ToList())
        {
            if (now - _faderSentAt.GetValueOrDefault(cc) < FaderThrottle) continue;
            _faderPending.Remove(cc);
            SendFader(cc, value, now, requests);
        }
        return requests;
    }

    private void HandleButton(int note, bool pressed, List<Func<int, string>> requests)
    {
        var control = _map.Resolve(note);
        switch (control.Kind)
        {
            case ControlKind.ExecButton:
                var bp = ButtonPage;
                requests.Add(s => Ma2Requests.Button(control.Exec, bp, 0, pressed, s));
                break;
            case ControlKind.FaderExecButton:
            case ControlKind.FaderMainButton:
                var fp = FaderPage;
                requests.Add(s => Ma2Requests.Button(control.Exec, fp, control.ButtonId, pressed, s));
                break;
            case ControlKind.PageSelect when pressed:
                SelectPage(control.Page, requests);
                break;
            case ControlKind.Shift:
                HandleShift(pressed, requests);
                break;
        }
    }

    private void SelectPage(int page, List<Func<int, string>> requests)
    {
        switch (_settings.PageSelect)
        {
            case PageSelectMode.ButtonPage:
                ButtonPage = page;
                if (_settings.ControlDeskPage) requests.Add(s => Ma2Requests.Command($"ButtonPage {page + 1}", s));
                break;
            case PageSelectMode.ButtonAndFaderPage:
                ButtonPage = page;
                FaderPage = page;
                if (_settings.ControlDeskPage) requests.Add(s => Ma2Requests.Command($"Page {page + 1}", s));
                break;
        }
    }

    private void HandleShift(bool pressed, List<Func<int, string>> requests)
    {
        var layout = _map.Layout;
        switch (layout.Shift)
        {
            case ShiftMode.Blackout:
                Blackout = pressed;
                var level = pressed ? "0" : Ma2Requests.Number(MasterValue * 100);
                requests.Add(s => Ma2Requests.Command($"SpecialMaster 2.1 At {level}", s));
                break;
            case ShiftMode.LearnSpeedMaster3 when pressed:
                requests.Add(s => Ma2Requests.Command("Learn SpecialMaster 3.1", s));
                break;
            case ShiftMode.ExecutorButton:
                var fp = FaderPage;
                requests.Add(s => Ma2Requests.Button(layout.MasterExec, fp, 0, pressed, s));
                break;
        }
    }

    private void HandleFader(int cc, int value, DateTimeOffset now, List<Func<int, string>> requests)
    {
        var index = cc - DeviceProfile.FaderCcBase;
        if (index < 0 || index > 8) return;
        FaderPositions[index] = value;
        var due = now - _faderSentAt.GetValueOrDefault(cc) >= FaderThrottle;
        if (due || value == 0 || value == 127)
        {
            _faderPending.Remove(cc);
            SendFader(cc, value, now, requests);
        }
        else
        {
            _faderPending[cc] = value;
        }
    }

    private void SendFader(int cc, int midiValue, DateTimeOffset now, List<Func<int, string>> requests)
    {
        _faderSentAt[cc] = now;
        var value = FaderCurve.ValueFor(midiValue);
        var fp = FaderPage;
        var layout = _map.Layout;
        if (cc != DeviceProfile.MasterFaderCc)
        {
            var exec = _map.FaderExec(cc);
            requests.Add(s => Ma2Requests.Fader(exec, fp, value, s));
            return;
        }
        switch (layout.MasterMode)
        {
            case MasterFaderMode.GrandMaster:
                MasterValue = value;
                if (!Blackout) requests.Add(s => Ma2Requests.Command($"SpecialMaster 2.1 At {Ma2Requests.Number(value * 100)}", s));
                break;
            case MasterFaderMode.SpeedMaster3:
                requests.Add(s => Ma2Requests.Command($"SpecialMaster 3.1 At {Ma2Requests.Number(value * 225)}", s));
                break;
            case MasterFaderMode.Executor:
                requests.Add(s => Ma2Requests.Fader(layout.MasterExec, fp, value, s));
                break;
        }
    }
}
