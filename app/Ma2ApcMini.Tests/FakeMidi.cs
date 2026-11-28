using Ma2ApcMini.Core.Device;

namespace Ma2ApcMini.Tests;

internal sealed class FakeMidiConnection : IMidiConnection
{
    private readonly object _gate = new();
    private readonly List<byte[]> _sent = [];
    public event Action<byte[]>? MessageReceived;
    public bool ThrowOnSend { get; set; }
    public bool Disposed { get; private set; }

    public List<byte[]> Sent { get { lock (_gate) return [.. _sent]; } }

    public void Send(byte[] message)
    {
        if (ThrowOnSend) throw new InvalidOperationException("port gone");
        lock (_gate) _sent.Add(message);
    }

    public void Raise(params byte[] data) => MessageReceived?.Invoke(data);
    public void Dispose() => Disposed = true;

    public int NoteOnCount => Sent.Count(m => m.Length == 3 && (m[0] & 0xF0) == 0x90);
    public int SysexRgbCount => Sent.Count(m => m.Length > 5 && m[0] == 0xF0 && m[1] == 0x47 && m[4] == 0x24);
    public int IdentityRequests => Sent.Count(m => m.SequenceEqual(MidiCodec.IdentityRequest));
}

internal sealed class FakeMidiBackend : IMidiBackend
{
    public volatile List<string> Inputs = [];
    public volatile List<string> Outputs = [];
    public bool FailOpen { get; set; }
    private readonly List<FakeMidiConnection> _opened = [];

    public List<FakeMidiConnection> Opened { get { lock (_opened) return [.. _opened]; } }
    public FakeMidiConnection Last => Opened[^1];

    public void Plug(string name = "APC mini mk2 Control") { Inputs = [name]; Outputs = [name]; }
    public void Unplug() { Inputs = []; Outputs = []; }

    public IReadOnlyList<string> InputNames() => Inputs;
    public IReadOnlyList<string> OutputNames() => Outputs;

    public IMidiConnection Open(string inputName, string outputName)
    {
        if (FailOpen) throw new IOException("busy");
        var c = new FakeMidiConnection();
        lock (_opened) _opened.Add(c);
        return c;
    }
}

internal static class Identity
{
    public static readonly byte[] Mk2 = [0xF0, 0x7E, 0x00, 0x06, 0x02, 0x47, 0x4F, 0x00, 0xF7];
    public static readonly byte[] Mk1 = [0xF0, 0x7E, 0x00, 0x06, 0x02, 0x47, 0x28, 0x00, 0xF7];
}
