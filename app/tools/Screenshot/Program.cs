using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Ma2ApcMini.App;
using Ma2ApcMini.App.Services;
using Ma2ApcMini.App.ViewModels;
using Ma2ApcMini.App.Views;
using Ma2ApcMini.Core.Demo;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Settings;

var outDir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(outDir);

AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .SetupWithoutStarting();

var desk = new DemoDesk();
desk.Start();

void Shoot(string name, AppSettings settings, Action<ApcEngine>? play = null)
{
    var store = new SettingsStore(Path.Combine(Path.GetTempPath(), $"ma2apcmini-shot-{name}.json"));
    var engine = new ApcEngine(settings with { MaHost = "127.0.0.1", MaPort = desk.Port }, midiBackend: null);
    var vm = new MainViewModel(engine, store, midi: null);
    var window = new MainWindow(vm) { Width = 1280, Height = 860 };
    Console.WriteLine("show"); window.Show(); Console.WriteLine("shown");
    engine.Start();
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (DateTime.UtcNow < deadline && (engine.Status().MaState != MaState.Online || engine.CurrentState?.Leds.Count == 0))
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(50);
    }
    Console.WriteLine("state " + engine.Status().MaState);
    play?.Invoke(engine);
    for (var i = 0; i < 20; i++)
    {
        Dispatcher.UIThread.RunJobs();
        Thread.Sleep(50);
    }
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    var frame = window.CaptureRenderedFrame();
    var path = Path.Combine(outDir, name + ".png");
    frame!.Save(path);
    Console.WriteLine("saved " + path);
    window.AllowClose = true;
    window.Close();
    engine.DisposeAsync().AsTask().Wait(3000);
}

void Press(ApcEngine e, params int[] notes)
{
    foreach (var n in notes)
    {
        e.HandleInput(InputEvent.Press(n));
        e.HandleInput(InputEvent.Release(n));
    }
}

Shoot("mk2-wing1", new AppSettings { Device = DeviceChoice.Mk2 }, e =>
{
    Press(e, 56, 59, 42, 33, 20, 0);
    e.HandleInput(InputEvent.Fader(48, 100));
    e.HandleInput(InputEvent.Fader(50, 64));
    e.HandleInput(InputEvent.Fader(56, 127));
});
Shoot("mk1-wing1", new AppSettings { Device = DeviceChoice.Mk1 }, e => Press(e, 56, 61, 45, 26));

desk.DisposeAsync().AsTask().Wait(2000);
