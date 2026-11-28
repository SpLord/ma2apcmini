namespace Ma2ApcMini.Core.Mapping;

/// <summary>Which part of the grandMA2 executor field the APC mirrors.</summary>
public enum LayoutPreset
{
    /// <summary>Executors 101-183 (rows of 15), faders 1-8 + grand master.</summary>
    Wing1,
    /// <summary>Executors 108-190 (rows of 15), faders 8-15 + speed master 3.</summary>
    Wing2,
    /// <summary>Executors 131-188 (rows of 10), faders 16-23 + grand master (old mk1 "wing 3").</summary>
    Wing3,
    /// <summary>All 64 pads = executors 101-178 (rows of 10), faders 1-8, fader 9 = executor 9 (old mk2 "wing 3").</summary>
    FullGrid,
    /// <summary>Like <see cref="FullGrid"/> but faders 16-23, fader 9 = executor 24 (old "Faders edition").</summary>
    FullGridFaders16,
}

public enum MasterFaderMode
{
    GrandMaster,
    SpeedMaster3,
    Executor,
}

public enum ShiftMode
{
    Blackout,
    LearnSpeedMaster3,
    ExecutorButton,
}

/// <summary>
/// Executor indices are 0-based as the web remote uses them:
/// execIndex 100 = button executor 101, execIndex 0 = fader executor 1.
/// </summary>
public sealed record Layout(
    LayoutPreset Preset,
    string Title,
    IReadOnlyList<int> MatrixRows,
    int FaderBase,
    MasterFaderMode MasterMode,
    ShiftMode Shift,
    int MasterExec,
    int ButtonPollStart,
    int ButtonPollCount,
    int FaderPollStart,
    int FaderPollCount)
{
    /// <summary>With only six executor rows, the two bottom pad rows are the buttons of the fader executors.</summary>
    public bool HasFaderButtonRows => MatrixRows.Count == 6;

    public static readonly Layout Wing1 = new(
        LayoutPreset.Wing1, "Wing 1 · Executor 101–183 · Fader 1–8",
        [100, 115, 130, 145, 160, 175], 0, MasterFaderMode.GrandMaster, ShiftMode.Blackout, 0,
        100, 90, 0, 10);

    public static readonly Layout Wing2 = new(
        LayoutPreset.Wing2, "Wing 2 · Executor 108–190 · Fader 8–15",
        [107, 122, 137, 152, 167, 182], 7, MasterFaderMode.SpeedMaster3, ShiftMode.LearnSpeedMaster3, 0,
        100, 90, 0, 15);

    public static readonly Layout Wing3 = new(
        LayoutPreset.Wing3, "Wing 3 · Executor 131–188 · Fader 16–23",
        [130, 140, 150, 160, 170, 180], 15, MasterFaderMode.GrandMaster, ShiftMode.Blackout, 0,
        130, 60, 15, 10);

    public static readonly Layout FullGrid = new(
        LayoutPreset.FullGrid, "Volles Raster · Executor 101–178 · Fader 1–9",
        [100, 110, 120, 130, 140, 150, 160, 170], 0, MasterFaderMode.Executor, ShiftMode.ExecutorButton, 8,
        100, 90, 0, 10);

    public static readonly Layout FullGridFaders16 = new(
        LayoutPreset.FullGridFaders16, "Volles Raster · Executor 101–178 · Fader 16–24",
        [100, 110, 120, 130, 140, 150, 160, 170], 15, MasterFaderMode.Executor, ShiftMode.ExecutorButton, 23,
        100, 90, 15, 10);

    public static IReadOnlyList<Layout> All { get; } = [Wing1, Wing2, Wing3, FullGrid, FullGridFaders16];

    public static Layout For(LayoutPreset preset) => All.First(l => l.Preset == preset);
}
