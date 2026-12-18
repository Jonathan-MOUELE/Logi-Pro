using System.Runtime.InteropServices;

namespace OpenCraft.Automation.Hardware;

public sealed record MidiDeviceInfo(int Index, string Name);
public sealed record MidiInputEvent(int Status, int Data1, int Data2, string Description);

/// <summary>
/// Cross-platform MIDI control surface input using native Windows winmm.dll with safe fallback on macOS.
/// Maps faders, rotary encoders, and transport pads to color grading and timeline transport.
/// </summary>
public sealed class MidiControlSurface : IDisposable
{
    private nint _hMidiIn;
    private WinMm.MidiInProc? _callbackDelegate;

    public bool IsConnected => _hMidiIn != 0;
    public event Action<MidiInputEvent>? MessageReceived;
    public event Action<string>? StatusChanged;

    public static List<MidiDeviceInfo> ListDevices()
    {
        var list = new List<MidiDeviceInfo>();
        if (!OperatingSystem.IsWindows()) return list;

        try
        {
            uint count = WinMm.midiInGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                var caps = new WinMm.MIDIINCAPS();
                if (WinMm.midiInGetDevCaps((nuint)i, ref caps, (uint)Marshal.SizeOf<WinMm.MIDIINCAPS>()) == 0)
                    list.Add(new MidiDeviceInfo(i, caps.szPname ?? $"MIDI Input {i}"));
            }
        }
        catch { }
        return list;
    }

    public bool Start(int deviceIndex = 0)
    {
        Stop();
        if (!OperatingSystem.IsWindows())
        {
            StatusChanged?.Invoke("MIDI matériel via CoreMIDI/OSC disponible (utilisez OSC ou Web Deck sur macOS)");
            return false;
        }

        try
        {
            if (WinMm.midiInGetNumDevs() <= (uint)deviceIndex)
            {
                StatusChanged?.Invoke("Aucun contrôleur MIDI détecté");
                return false;
            }

            _callbackDelegate = OnMidiCallback;
            uint res = WinMm.midiInOpen(out _hMidiIn, (uint)deviceIndex, _callbackDelegate, 0, WinMm.CALLBACK_FUNCTION);
            if (res != 0 || _hMidiIn == 0)
            {
                _hMidiIn = 0;
                StatusChanged?.Invoke($"Impossible d'ouvrir le périphérique MIDI ({res})");
                return false;
            }

            WinMm.midiInStart(_hMidiIn);
            StatusChanged?.Invoke($"MIDI connecté (#{deviceIndex})");
            return true;
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke($"Erreur MIDI : {ex.Message}");
            return false;
        }
    }

    public void Stop()
    {
        if (!OperatingSystem.IsWindows() || _hMidiIn == 0) return;
        try
        {
            WinMm.midiInStop(_hMidiIn);
            WinMm.midiInClose(_hMidiIn);
        }
        catch { }
        finally
        {
            _hMidiIn = 0;
            _callbackDelegate = null;
            StatusChanged?.Invoke("MIDI déconnecté");
        }
    }

    private void OnMidiCallback(nint hMidiIn, uint wMsg, nuint dwInstance, nuint dwParam1, nuint dwParam2)
    {
        const uint MIM_DATA = 0x3C3;
        if (wMsg != MIM_DATA) return;

        int raw = (int)(dwParam1 & 0xFFFFFF);
        int status = raw & 0xFF;
        int d1 = (raw >> 8) & 0xFF;
        int d2 = (raw >> 16) & 0xFF;
        int cmd = status & 0xF0;

        string desc = cmd switch
        {
            0xB0 => $"CC #{d1} = {d2}",
            0x90 when d2 > 0 => $"Note On #{d1} (v={d2})",
            _ => $"Msg 0x{status:X2} ({d1},{d2})"
        };
        MessageReceived?.Invoke(new MidiInputEvent(status, d1, d2, desc));
    }

    public void Dispose() => Stop();

    private static class WinMm
    {
        public const uint CALLBACK_FUNCTION = 0x30000;
        public delegate void MidiInProc(nint hMidiIn, uint wMsg, nuint dwInstance, nuint dwParam1, nuint dwParam2);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct MIDIINCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string? szPname;
            public uint dwSupport;
        }

        [DllImport("winmm.dll")]
        public static extern uint midiInGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        public static extern uint midiInGetDevCaps(nuint uDeviceID, ref MIDIINCAPS lpMidiInCaps, uint cbMidiInCaps);

        [DllImport("winmm.dll")]
        public static extern uint midiInOpen(out nint lphMidiIn, uint uDeviceID, MidiInProc dwCallback, nuint dwInstance, uint fdwOpen);

        [DllImport("winmm.dll")]
        public static extern uint midiInStart(nint hMidiIn);

        [DllImport("winmm.dll")]
        public static extern uint midiInStop(nint hMidiIn);

        [DllImport("winmm.dll")]
        public static extern uint midiInClose(nint hMidiIn);
    }
}
