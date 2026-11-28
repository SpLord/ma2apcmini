using Ma2ApcMini.Core.Demo;
using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Engine;
using Ma2ApcMini.Core.Ma2;
using Ma2ApcMini.Core.Settings;

namespace Ma2ApcMini.Tests;

/// <summary>Demo mode: no APC, no grandMA2 - the preview against the built-in desk.</summary>
public class DemoTests
{
    [Fact]
    public async Task DemoDeskWithoutDeviceTogglesExecutorFromPreview()
    {
        await using var engine = new ApcEngine(new AppSettings { DemoDesk = true, Device = DeviceChoice.Mk1 }, midiBackend: null, T.Fast);
        engine.Start();
        await Wait.AssertAsync(() => engine.Status().MaState == MaState.Online && engine.Status().Demo, "demo online", 8000);

        // top left pad = executor 101; pick one that is programmed on the demo desk
        Assert.NotNull(DemoDesk.Appearance(0, 100));
        await Wait.AssertAsync(() => engine.CurrentState?.Led(56).Velocity == 5, "pad 56 programmed (yellow)", 5000);

        engine.HandleInput(InputEvent.Press(56));
        engine.HandleInput(InputEvent.Release(56));
        await Wait.AssertAsync(() => engine.CurrentState?.Led(56).Velocity == 1, "pad 56 running (green)", 5000);
    }

    [Fact]
    public async Task SwitchingDemoOffConnectsToTheConfiguredDeskAgain()
    {
        var settings = new AppSettings { DemoDesk = true, MaHost = "127.0.0.1", MaPort = 9 };
        await using var engine = new ApcEngine(settings, midiBackend: null, T.Fast);
        engine.Start();
        await Wait.AssertAsync(() => engine.Status().MaState == MaState.Online, "demo online", 8000);

        engine.ApplySettings(settings with { DemoDesk = false });
        await Wait.AssertAsync(() => engine.Status().MaState != MaState.Online && !engine.Status().Demo, "left demo", 8000);
    }
}
