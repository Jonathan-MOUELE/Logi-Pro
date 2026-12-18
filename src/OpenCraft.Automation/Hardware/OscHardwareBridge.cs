using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpenCraft.Automation.Hardware;

public sealed record OscMessage(string Address, List<object> Arguments);

/// <summary>
/// Zero-dependency OSC 1.0 UDP server and telemetry broadcaster for TouchOSC, Loupedeck, hardware faders, and live shows.
/// </summary>
public sealed class OscHardwareBridge : IDisposable
{
    private UdpClient? _rxClient;
    private UdpClient? _txClient;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;

    public bool IsRunning => _listenTask is { IsCompleted: false };
    public int ListenPort { get; private set; }
    public int FeedbackPort { get; private set; }
    public string FeedbackHost { get; private set; } = "127.0.0.1";

    public event Action<OscMessage>? MessageReceived;
    public event Action<string>? StatusChanged;

    public void Start(int listenPort = 9000, int feedbackPort = 9001, string feedbackHost = "127.0.0.1")
    {
        Stop();
        ListenPort = listenPort;
        FeedbackPort = feedbackPort;
        FeedbackHost = string.IsNullOrWhiteSpace(feedbackHost) ? "127.0.0.1" : feedbackHost;

        _rxClient = new UdpClient(new IPEndPoint(IPAddress.Any, listenPort));
        _txClient = new UdpClient();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _listenTask = Task.Run(() => ReceiveLoopAsync(ct), ct);
        StatusChanged?.Invoke($"OSC actif UDP :{listenPort}");
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _rxClient?.Close(); _rxClient?.Dispose(); } catch { }
        try { _txClient?.Dispose(); } catch { }
        _rxClient = null;
        _txClient = null;
        _cts?.Dispose();
        _cts = null;
        _listenTask = null;
        StatusChanged?.Invoke("OSC arrêté");
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var client = _rxClient;
        if (client == null) return;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var res = await client.ReceiveAsync(ct);
                if (TryDecodePacket(res.Buffer, out var msg) && msg != null)
                    MessageReceived?.Invoke(msg);
            }
            catch (OperationCanceledException) { break; }
            catch { }
        }
    }

    public void SendFeedback(string address, params object[] args)
    {
        if (_txClient == null || FeedbackPort <= 0) return;
        try
        {
            byte[] packet = EncodeMessage(address, args);
            _txClient.Send(packet, packet.Length, FeedbackHost, FeedbackPort);
        }
        catch { }
    }

    public static byte[] EncodeMessage(string address, params object[] args)
    {
        using var ms = new MemoryStream();
        WriteOscString(ms, address.StartsWith('/') ? address : "/" + address);

        var tagSb = new StringBuilder(",");
        foreach (var a in args)
        {
            tagSb.Append(a switch
            {
                int => 'i',
                float or double => 'f',
                bool b => b ? 'T' : 'F',
                _ => 's'
            });
        }
        WriteOscString(ms, tagSb.ToString());

        Span<byte> buf4 = stackalloc byte[4];
        foreach (var a in args)
        {
            switch (a)
            {
                case int iv:
                    BinaryPrimitives.WriteInt32BigEndian(buf4, iv);
                    ms.Write(buf4);
                    break;
                case float fv:
                    BinaryPrimitives.WriteSingleBigEndian(buf4, fv);
                    ms.Write(buf4);
                    break;
                case double dv:
                    BinaryPrimitives.WriteSingleBigEndian(buf4, (float)dv);
                    ms.Write(buf4);
                    break;
                case bool:
                    break;
                default:
                    WriteOscString(ms, a?.ToString() ?? "");
                    break;
            }
        }
        return ms.ToArray();
    }

    public static bool TryDecodePacket(ReadOnlySpan<byte> data, out OscMessage? message)
    {
        message = null;
        if (data.Length < 4 || data[0] != (byte)'/') return false;

        int offset = 0;
        if (!TryReadOscString(data, ref offset, out string address)) return false;

        var args = new List<object>();
        if (offset < data.Length && data[offset] == (byte)',')
        {
            if (!TryReadOscString(data, ref offset, out string tags)) return false;
            for (int i = 1; i < tags.Length; i++)
            {
                switch (tags[i])
                {
                    case 'i':
                        if (offset + 4 > data.Length) return false;
                        args.Add(BinaryPrimitives.ReadInt32BigEndian(data.Slice(offset, 4)));
                        offset += 4;
                        break;
                    case 'f':
                        if (offset + 4 > data.Length) return false;
                        args.Add(BinaryPrimitives.ReadSingleBigEndian(data.Slice(offset, 4)));
                        offset += 4;
                        break;
                    case 's':
                        if (!TryReadOscString(data, ref offset, out string str)) return false;
                        args.Add(str);
                        break;
                    case 'T':
                        args.Add(1);
                        break;
                    case 'F':
                        args.Add(0);
                        break;
                }
            }
        }

        message = new OscMessage(address, args);
        return true;
    }

    private static void WriteOscString(Stream s, string value)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        s.Write(utf8, 0, utf8.Length);
        s.WriteByte(0);
        int total = utf8.Length + 1;
        int pad = (4 - (total % 4)) % 4;
        for (int i = 0; i < pad; i++) s.WriteByte(0);
    }

    private static bool TryReadOscString(ReadOnlySpan<byte> data, ref int offset, out string result)
    {
        result = string.Empty;
        int start = offset;
        while (offset < data.Length && data[offset] != 0) offset++;
        if (offset >= data.Length) return false;
        result = Encoding.UTF8.GetString(data[start..offset]);
        offset++; // null terminator
        int rem = offset % 4;
        if (rem != 0) offset += 4 - rem;
        return true;
    }

    public void Dispose() => Stop();
}
