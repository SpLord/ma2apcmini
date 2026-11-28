using Ma2ApcMini.Core.Device;
using Ma2ApcMini.Core.Ma2;

namespace Ma2ApcMini.Core.Engine;

public enum ModelSource
{
    /// <summary>No device: preview only, model from the settings or mk2.</summary>
    Virtual,
    PortName,
    Identity,
    Settings,
}

public sealed record EngineStatus(
    MaState MaState,
    int Session,
    DateTimeOffset LastDataAt,
    bool ApcConnected,
    string? PortName,
    DeviceModel Model,
    ModelSource ModelSource,
    DateTimeOffset LastKeyAt,
    int ButtonPage,
    int FaderPage,
    bool Demo = false);

public sealed record LogEntry(DateTimeOffset At, string Message);
