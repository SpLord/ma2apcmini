using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Ma2ApcMini.App.Services;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Mapping;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.App.ViewModels;

public enum TrayLevel
{
    Ok,
    Warning,
    Error,
}

public sealed partial class MainViewModel : ObservableObject
{
    private const int MaxLogLines = 400;

    private readonly ApcEngine _engine;
    private readonly SettingsStore _store;
    private readonly IMidiBackend? _midi;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _statusTimer;
    private bool _loading;

    // ---- settings ----
    [ObservableProperty] private string _maHost = "";
    [ObservableProperty] private decimal _maPort = 80;
    [ObservableProperty] private string _user = "";
    [ObservableProperty] private string _password = "";
    [ObservableProperty] private Option<LayoutPreset> _layout = Options.Layouts[0];
    [ObservableProperty] private Option<PageSelectMode> _pageSelect = Options.PageSelect[1];
    [ObservableProperty] private bool _controlDeskPage;
    [ObservableProperty] private Option<ColorMode> _colorMode = Options.ColorModes[0];
    [ObservableProperty] private Option<ColorScheme> _colorScheme = Options.ColorSchemes[0];
    [ObservableProperty] private double _brightness = 6;
    [ObservableProperty] private bool _blink;
    [ObservableProperty] private Option<DeviceChoice> _device = Options.Devices[0];
    [ObservableProperty] private string _midiPort = AutoPort;
    [ObservableProperty] private bool _startMinimized;
    [ObservableProperty] private bool _autostart;
    [ObservableProperty] private bool _showLabels = true;
    [ObservableProperty] private bool _demoDesk;

    // ---- state ----
    [ObservableProperty] private DeviceState? _deviceState;
    [ObservableProperty] private IReadOnlyDictionary<int, string>? _labels;
    [ObservableProperty] private string _maTitle = "";
    [ObservableProperty] private string _maDetail = "";
    [ObservableProperty] private IBrush _maColor = Amber;
    [ObservableProperty] private string _apcTitle = "";
    [ObservableProperty] private string _apcDetail = "";
    [ObservableProperty] private IBrush _apcColor = Amber;
    [ObservableProperty] private string _badge = "VORSCHAU";
    [ObservableProperty] private bool _isMk2 = true;

    public const string AutoPort = "Automatisch";
    private static readonly IBrush Green = new SolidColorBrush(Color.Parse("#22C55E"));
    private static readonly IBrush Amber = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush Red = new SolidColorBrush(Color.Parse("#EF4444"));

    public MainViewModel(ApcEngine engine, SettingsStore store, IMidiBackend? midi)
    {
        _engine = engine;
        _store = store;
        _midi = midi;
        _saveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => SaveNow());
        _statusTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => RefreshStatus(_engine.Status()));

        LoadFrom(engine.Settings);
        engine.LogAdded += e => Dispatcher.UIThread.Post(() => AddLog(e));
        engine.DeviceStateChanged += s => Dispatcher.UIThread.Post(() => OnDeviceState(s));
        engine.StatusChanged += s => Dispatcher.UIThread.Post(() => RefreshStatus(s));
        if (engine.CurrentState is { } current) OnDeviceState(current);
        RefreshStatus(engine.Status());
        RefreshPorts();
        _statusTimer.Start();
    }

    public event Action<TrayLevel, string>? TrayChanged;

    public IReadOnlyList<Option<LayoutPreset>> LayoutOptions => Options.Layouts;
    public IReadOnlyList<Option<PageSelectMode>> PageSelectOptions => Options.PageSelect;
    public IReadOnlyList<Option<ColorMode>> ColorModeOptions => Options.ColorModes;
    public IReadOnlyList<Option<ColorScheme>> ColorSchemeOptions => Options.ColorSchemes;
    public IReadOnlyList<Option<DeviceChoice>> DeviceOptions => Options.Devices;
    public ObservableCollection<string> Ports { get; } = [AutoPort];
    public ObservableCollection<string> Log { get; } = [];
    public string Version => AppInfo.Display;
    public string LogFile => FileLog.FilePath;
    public bool AutostartSupported => Services.Autostart.IsSupported;

    public void HandleInput(InputEvent input) => _engine.HandleInput(input);

    public void RefreshPorts()
    {
        if (_midi is null) return;
        Task.Run(() =>
        {
            try { return _midi.InputNames().ToList(); }
            catch { return new List<string>(); }
        }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
        {
            var wanted = new List<string> { AutoPort };
            wanted.AddRange(t.Result);
            if (MidiPort != AutoPort && !wanted.Contains(MidiPort)) wanted.Add(MidiPort);
            if (wanted.SequenceEqual(Ports)) return;
            var keep = MidiPort;
            Ports.Clear();
            foreach (var p in wanted) Ports.Add(p);
            MidiPort = keep;
        }));
    }

    partial void OnShowLabelsChanged(bool value) => ScheduleSave();

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading) return;
        switch (e.PropertyName)
        {
            case nameof(MaHost) or nameof(MaPort) or nameof(User) or nameof(Password) or nameof(Layout)
                or nameof(PageSelect) or nameof(ControlDeskPage) or nameof(ColorMode) or nameof(ColorScheme)
                or nameof(Brightness) or nameof(Blink) or nameof(Device) or nameof(MidiPort)
                or nameof(StartMinimized) or nameof(Autostart) or nameof(DemoDesk):
                ScheduleSave();
                break;
        }
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private AppSettings ToSettings() => new()
    {
        MaHost = MaHost,
        MaPort = (int)MaPort,
        User = User,
        Password = Password,
        Layout = Layout.Value,
        PageSelect = PageSelect.Value,
        ControlDeskPage = ControlDeskPage,
        ColorMode = ColorMode.Value,
        ColorScheme = ColorScheme.Value,
        Brightness = (int)Math.Round(Brightness),
        Blink = Blink,
        Device = Device.Value,
        MidiPort = MidiPort == AutoPort ? "" : MidiPort ?? "",
        StartMinimized = StartMinimized,
        Autostart = Autostart,
        ShowLabels = ShowLabels,
        DemoDesk = DemoDesk,
    };

    private void SaveNow()
    {
        _saveTimer.Stop();
        var old = _engine.Settings;
        var settings = ToSettings().Normalized();
        _engine.ApplySettings(settings);
        if (old.Autostart != settings.Autostart) Services.Autostart.Apply(settings.Autostart);
        try
        {
            _store.Save(settings);
        }
        catch (Exception e)
        {
            AddLog(new LogEntry(DateTimeOffset.Now, "Einstellungen konnten nicht gespeichert werden: " + e.Message));
        }
        UpdateLabels();
    }

    private void LoadFrom(AppSettings s)
    {
        _loading = true;
        MaHost = s.MaHost;
        MaPort = s.MaPort;
        User = s.User;
        Password = s.Password;
        Layout = Options.Find(Options.Layouts, s.Layout);
        PageSelect = Options.Find(Options.PageSelect, s.PageSelect);
        ControlDeskPage = s.ControlDeskPage;
        ColorMode = Options.Find(Options.ColorModes, s.ColorMode);
        ColorScheme = Options.Find(Options.ColorSchemes, s.ColorScheme);
        Brightness = s.Brightness;
        Blink = s.Blink;
        Device = Options.Find(Options.Devices, s.Device);
        MidiPort = string.IsNullOrEmpty(s.MidiPort) ? AutoPort : s.MidiPort;
        if (!Ports.Contains(MidiPort)) Ports.Add(MidiPort);
        StartMinimized = s.StartMinimized;
        Autostart = s.Autostart;
        ShowLabels = s.ShowLabels;
        DemoDesk = s.DemoDesk;
        _loading = false;
    }

    private void OnDeviceState(DeviceState state)
    {
        var modelChanged = DeviceState?.Model != state.Model;
        DeviceState = state;
        IsMk2 = state.Model == DeviceModel.Mk2;
        if (modelChanged || Labels is null) UpdateLabels();
    }

    private void UpdateLabels()
    {
        var model = DeviceState?.Model ?? DeviceModel.Mk2;
        var map = new PadMap(Core.Mapping.Layout.For(Layout.Value), DeviceProfile.For(model));
        var labels = new Dictionary<int, string>();
        for (var note = 0; note < DeviceProfile.PadCount; note++)
        {
            var c = map.Resolve(note);
            labels[note] = c.Kind == ControlKind.FaderExecButton ? $"F{c.Exec + 1}·{c.ButtonId}" : (c.Exec + 1).ToString();
        }
        Labels = labels;
    }

    private void RefreshStatus(EngineStatus s)
    {
        var host = _engine.Settings.MaHost;
        switch (s.MaState)
        {
            case MaState.Online when s.Demo:
                MaTitle = "Demo-Pult aktiv";
                MaDetail = $"Simulierte grandMA2 · Button-Seite {s.ButtonPage + 1} · Fader-Seite {s.FaderPage + 1} · Pads anklicken schaltet Executors";
                MaColor = Amber;
                break;
            case MaState.Online:
                var age = (DateTimeOffset.UtcNow - s.LastDataAt).TotalSeconds;
                MaTitle = "grandMA2 verbunden";
                MaDetail = $"{host} · Sitzung {s.Session} · Button-Seite {s.ButtonPage + 1} · Fader-Seite {s.FaderPage + 1}"
                    + (age > 2 ? $" · keine Daten seit {age:0} s" : "");
                MaColor = age > 2 ? Amber : Green;
                break;
            case MaState.Connecting:
                MaTitle = "Verbinde mit grandMA2 …";
                MaDetail = _engine.Settings.MaUrl;
                MaColor = Amber;
                break;
            case MaState.LoggingIn:
                MaTitle = "Melde bei grandMA2 an …";
                MaDetail = $"{host} · Benutzer {_engine.Settings.User}";
                MaColor = Amber;
                break;
            default:
                MaTitle = "grandMA2 nicht erreichbar";
                MaDetail = $"{host} · versucht es automatisch weiter";
                MaColor = Red;
                break;
        }

        var name = DeviceProfile.For(s.Model).DisplayName;
        if (s.ApcConnected)
        {
            ApcTitle = $"{name} verbunden";
            var source = s.ModelSource switch
            {
                ModelSource.Identity => "Modell vom Gerät gemeldet",
                ModelSource.Settings => "Modell aus den Einstellungen",
                _ => "Modell am Portnamen erkannt",
            };
            ApcDetail = $"{s.PortName} · {source}"
                + (s.LastKeyAt == default ? "" : $" · letzte Taste vor {(DateTimeOffset.UtcNow - s.LastKeyAt).TotalSeconds:0} s");
            ApcColor = Green;
            Badge = "USB";
        }
        else
        {
            ApcTitle = "Kein APC mini angeschlossen";
            ApcDetail = "Vorschau aktiv – Tasten und Fader hier anklicken";
            ApcColor = Amber;
            Badge = "VORSCHAU";
        }

        var level = s.MaState == MaState.Online && s.ApcConnected ? TrayLevel.Ok
            : s.MaState == MaState.Offline ? TrayLevel.Error : TrayLevel.Warning;
        TrayChanged?.Invoke(level, $"ma2apcmini {AppInfo.Display}\n{MaTitle}\n{ApcTitle}");
    }

    private void AddLog(LogEntry e)
    {
        FileLog.Write(e.Message, e.At);
        Log.Add($"{e.At:HH:mm:ss}  {e.Message}");
        while (Log.Count > MaxLogLines) Log.RemoveAt(0);
    }
}
