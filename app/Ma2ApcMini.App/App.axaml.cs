using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Ma2ApcMini.App.Services;
using Ma2ApcMini.App.ViewModels;
using Ma2ApcMini.App.Views;
using Ma2ApcMini.Core.Demo;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Midi;

namespace Ma2ApcMini.App;

public partial class App : Application
{
    private ApcEngine? _engine;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private TrayLevel? _trayLevel;
    private DemoDesk? _demoDesk;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var demo = desktop.Args?.Contains("--demo") ?? false;
            var store = demo ? SettingsStore.Demo() : SettingsStore.Default();
            var settings = store.Load();
            if (demo)
            {
                // a simulated desk on this computer, for trying the app without grandMA2
                _demoDesk = new DemoDesk();
                _demoDesk.Start();
                settings = settings with { MaHost = "127.0.0.1", MaPort = _demoDesk.Port };
            }
            var midi = new DryWetMidiBackend();

            _engine = new ApcEngine(settings, midi);
            var vm = new MainViewModel(_engine, store, midi);
            _window = new MainWindow(vm);
            CreateTray(desktop);
            vm.TrayChanged += UpdateTray;
            _engine.Start();
            FileLog.Write($"--- ma2apcmini {AppInfo.Display} gestartet, Einstellungen: {store.Path}");

            var minimized = settings.StartMinimized || (desktop.Args?.Contains("--minimized") ?? false);
            if (!minimized) _window.Show();

            desktop.ShutdownRequested += (_, _) => Shutdown();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void CreateTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var open = new NativeMenuItem("Fenster öffnen");
        open.Click += (_, _) => ShowWindow();
        var quit = new NativeMenuItem("Beenden");
        quit.Click += (_, _) =>
        {
            Shutdown();
            desktop.Shutdown();
        };
        _tray = new TrayIcon
        {
            Icon = TrayImage(TrayLevel.Warning),
            ToolTipText = "ma2apcmini",
            Menu = new NativeMenu { Items = { open, new NativeMenuItemSeparator(), quit } },
            IsVisible = true,
        };
        _tray.Clicked += (_, _) => ShowWindow();
        TrayIcon.SetIcons(this, [_tray]);
    }

    private void UpdateTray(TrayLevel level, string tooltip)
    {
        if (_tray is null) return;
        _tray.ToolTipText = tooltip;
        if (_trayLevel == level) return;
        _trayLevel = level;
        _tray.Icon = TrayImage(level);
    }

    private static WindowIcon TrayImage(TrayLevel level)
    {
        var name = level switch { TrayLevel.Ok => "ok", TrayLevel.Error => "off", _ => "warn" };
        using var stream = AssetLoader.Open(new Uri($"avares://ma2apcmini/Assets/tray-{name}.png"));
        return new WindowIcon(new Bitmap(stream));
    }

    private void ShowWindow()
    {
        if (_window is null) return;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Shutdown()
    {
        if (_engine is null) return;
        var engine = _engine;
        _engine = null;
        if (_window is not null) _window.AllowClose = true;
        if (_tray is not null) _tray.IsVisible = false;
        try
        {
            // switch the pads off and say goodbye to the desk
            Task.Run(async () => await engine.DisposeAsync()).Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception e)
        {
            FileLog.Write("Fehler beim Beenden: " + e.Message);
        }
        if (_demoDesk is not null) Task.Run(async () => await _demoDesk.DisposeAsync()).Wait(TimeSpan.FromSeconds(1));
        FileLog.Write("--- ma2apcmini beendet");
    }
}
