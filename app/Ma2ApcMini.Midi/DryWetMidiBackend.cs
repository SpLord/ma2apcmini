using Ma2ApcMini.Core.Device;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;

namespace Ma2ApcMini.Midi;

/// <summary>System MIDI ports via DryWetMIDI (WinMM on Windows, CoreMIDI on macOS).</summary>
public sealed class DryWetMidiBackend : IMidiBackend
{
    public IReadOnlyList<string> InputNames() => Names(InputDevice.GetAll());

    public IReadOnlyList<string> OutputNames() => Names(OutputDevice.GetAll());

    public IMidiConnection Open(string inputName, string outputName)
    {
        InputDevice? input = null;
        OutputDevice? output = null;
        try
        {
            input = InputDevice.GetByName(inputName);
            output = OutputDevice.GetByName(outputName);
            return new Connection(input, output);
        }
        catch
        {
            input?.Dispose();
            output?.Dispose();
            throw;
        }
    }

    private static List<string> Names<T>(ICollection<T> devices) where T : MidiDevice
    {
        var names = devices.Select(d => d.Name).ToList();
        foreach (var d in devices) d.Dispose();
        return names;
    }

    private sealed class Connection : IMidiConnection
    {
        private readonly InputDevice _input;
        private readonly OutputDevice _output;
        private readonly BytesToMidiEventConverter _toEvent = new() { };
        private readonly object _sendGate = new();

        public Connection(InputDevice input, OutputDevice output)
        {
            _input = input;
            _output = output;
            _input.EventReceived += OnEvent;
            _input.StartEventsListening();
            _output.PrepareForEventsSending();
        }

        public event Action<byte[]>? MessageReceived;

        public void Send(byte[] message)
        {
            MidiEvent midiEvent = message[0] == 0xF0
                ? new NormalSysExEvent(message[1..]) // DryWetMIDI keeps F7 in the data, not F0
                : _toEvent.Convert(message);
            lock (_sendGate) _output.SendEvent(midiEvent);
        }

        private void OnEvent(object? sender, MidiEventReceivedEventArgs e)
        {
            byte[] bytes;
            switch (e.Event)
            {
                case SysExEvent sysEx:
                    bytes = [0xF0, .. sysEx.Data];
                    break;
                case NoteOnEvent on:
                    bytes = [(byte)(0x90 | on.Channel), on.NoteNumber, on.Velocity];
                    break;
                case NoteOffEvent off:
                    bytes = [(byte)(0x80 | off.Channel), off.NoteNumber, off.Velocity];
                    break;
                case ControlChangeEvent cc:
                    bytes = [(byte)(0xB0 | cc.Channel), cc.ControlNumber, cc.ControlValue];
                    break;
                default:
                    return;
            }
            MessageReceived?.Invoke(bytes);
        }

        public void Dispose()
        {
            _input.EventReceived -= OnEvent;
            try { _input.StopEventsListening(); } catch { /* device may be gone */ }
            _input.Dispose();
            _output.Dispose();
        }
    }
}
