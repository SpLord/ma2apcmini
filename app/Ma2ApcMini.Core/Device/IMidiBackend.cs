namespace Ma2ApcMini.Core.Device;

/// <summary>Access to the system's MIDI ports (DryWetMIDI in the app, a fake in tests).</summary>
public interface IMidiBackend
{
    IReadOnlyList<string> InputNames();
    IReadOnlyList<string> OutputNames();

    /// <summary>Opens both directions. Throws if a port cannot be opened.</summary>
    IMidiConnection Open(string inputName, string outputName);
}

public interface IMidiConnection : IDisposable
{
    /// <summary>Raised on a MIDI thread for every complete message (SysEx included).</summary>
    event Action<byte[]>? MessageReceived;

    /// <summary>Sends one message. Throws when the device is gone.</summary>
    void Send(byte[] message);
}

/// <summary>Picks the APC mini ports out of the system's port list.</summary>
public static class PortMatcher
{
    public sealed record Match(string Input, string Output, DeviceModel? ModelByName);

    public static Match? Find(IReadOnlyList<string> inputs, IReadOnlyList<string> outputs, string preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            var input = inputs.FirstOrDefault(n => n.Equals(preferred, StringComparison.OrdinalIgnoreCase));
            var output = outputs.FirstOrDefault(n => n.Equals(preferred, StringComparison.OrdinalIgnoreCase));
            return input is not null && output is not null ? new Match(input, output, ModelFromName(input)) : null;
        }
        var bestIn = Best(inputs);
        if (bestIn is null) return null;
        var model = ModelFromName(bestIn);
        // the output must belong to the same model
        var bestOut = Best(outputs.Where(n => ModelFromName(n) == model).ToList());
        return bestOut is null ? null : new Match(bestIn, bestOut, model);
    }

    public static DeviceModel? ModelFromName(string name)
    {
        if (!IsApcMini(name)) return null;
        return name.Contains("mk2", StringComparison.OrdinalIgnoreCase) ? DeviceModel.Mk2 : DeviceModel.Mk1;
    }

    private static bool IsApcMini(string name) =>
        name.Replace(" ", "").Contains("APCMINI", StringComparison.OrdinalIgnoreCase);

    private static string? Best(IReadOnlyList<string> names) =>
        names.Where(IsApcMini)
            // the mk2 has a second "Notes" port and Windows adds MIDIIN2/MIDIOUT2 aliases: skip those
            .OrderBy(n => n.Contains("Notes", StringComparison.OrdinalIgnoreCase)
                       || n.StartsWith("MIDIIN", StringComparison.OrdinalIgnoreCase)
                       || n.StartsWith("MIDIOUT", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(n => n.Contains("Control", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(n => n.Length)
            .FirstOrDefault();
}
