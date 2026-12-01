using System.Collections.Concurrent;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Device;

/// <summary>
/// Emulated AX-Edge backed by a backup folder. Answers Identity Request and RQ1 like the unit
/// (DT1 replies split into ≤256-byte packets, no reply for unknown addresses) and stores DT1 writes in memory.
/// Nothing is ever written back to the backup files.
/// </summary>
public sealed class VirtualAxEdge : IMidiTransport, IMidiNoteSource
{
    private readonly ConcurrentDictionary<int, byte> _memory = new();
    private readonly BlockingCollection<byte[]> _outbox = new();
    private readonly Thread _sender;

    public string Name { get; }
    public event Action<byte[]>? SysExReceived;

    public event Action<MidiChannelMessage>? ChannelMessage;

    /// <summary>Simulates playing the keyboard (note on, or off with velocity 0) – for the tools and tests.</summary>
    public void Play(int note, int velocity, int channel = 1) =>
        ChannelMessage?.Invoke(new MidiChannelMessage((byte)(0x90 | (channel - 1)), (byte)note, (byte)velocity));

    /// <summary>Every DT1 the editor sent, for diagnostics and tests.</summary>
    public ConcurrentQueue<Dt1Message> Writes { get; } = new();

    /// <summary>Data requests (RQ1) answered so far – for tests that count round trips.</summary>
    public int Requests => _requests;
    private int _requests;

    /// <summary>Simulated reply latency per packet.</summary>
    public TimeSpan Latency { get; set; } = TimeSpan.FromMilliseconds(2);

    public VirtualAxEdge(IEnumerable<Dt1Message> image, string name = "Virtual AX-Edge")
    {
        Name = name;
        foreach (var m in image) Store(m.Address, m.Data);
        InitialiseTemporaryArea();
        _sender = new Thread(SendLoop) { IsBackground = true, Name = "VirtualAxEdge" };
        _sender.Start();
    }

    public static VirtualAxEdge FromBackup(string folder) =>
        new(BackupReader.ReadAllMessages(folder), $"Virtual AX-Edge ({Path.GetFileName(folder)})");

    public void SendSysEx(byte[] message)
    {
        if (message.SequenceEqual(RolandSysEx.BuildIdentityRequest()) ||
            (message.Length == 6 && message[1] == 0x7E && message[3] == 0x06 && message[4] == 0x01))
        {
            _outbox.Add([0xF0, 0x7E, 0x7F, 0x06, 0x02, 0x41, 0x52, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0xF7]);
            return;
        }

        switch (RolandSysEx.GetRolandCommand(message))
        {
            case RolandSysEx.CommandRq1 when message.Length == 18:
                Interlocked.Increment(ref _requests);
                AnswerRq1(RolandAddress.FromBytes(message.AsSpan(8, 4)), RolandAddress.FromBytes(message.AsSpan(12, 4)).Value);
                break;
            case RolandSysEx.CommandDt1:
                if (RolandSysEx.TryParseDt1(message, out var dt1, out _))
                {
                    Store(dt1!.Address, dt1.Data);
                    Writes.Enqueue(dt1);
                }
                break;
        }
    }

    public byte[]? Peek(RolandAddress address, int size)
    {
        var data = new byte[size];
        for (var i = 0; i < size; i++)
            if (!_memory.TryGetValue(address.Value + i, out data[i])) return null;
        return data;
    }

    private void AnswerRq1(RolandAddress address, int size)
    {
        var data = Peek(address, size);
        if (data is null) return; // the unit stays silent for addresses it doesn't have
        for (var off = 0; off < size; off += 256)
            _outbox.Add(SysExFile.BuildDt1(address + off, data.AsSpan(off, Math.Min(256, size - off))));
    }

    private void Store(RolandAddress address, byte[] data)
    {
        for (var i = 0; i < data.Length; i++) _memory[address.Value + i] = data[i];
    }

    /// <summary>The backup has no Temporary/Setup area; start as if User Program 001 were selected.</summary>
    private void InitialiseTemporaryArea()
    {
        Store(AxEdgeMap.Setup, [84, 0, 0]);
        foreach (var def in AxEdgeLayout.Program)
        {
            var src = Peek(AxEdgeMap.UserProgram(1) + def.Offset, def.Length);
            if (src is not null) Store(AxEdgeMap.TemporaryProgram + def.Offset, src);
        }
        for (var t = 0; t < 5; t++)
        {
            var temporaryTone = AxEdgeMap.TemporaryProgram + RolandAddress.FromBytes(0, (byte)(1 + 2 * t), 0, 0);
            foreach (var def in AxEdgeLayout.Tone)
            {
                var src = Peek(AxEdgeMap.UserTone(1) + def.Offset, def.Length);
                if (src is not null) Store(temporaryTone + def.Offset, src);
            }
        }
    }

    private void SendLoop()
    {
        try
        {
            foreach (var msg in _outbox.GetConsumingEnumerable())
            {
                if (Latency > TimeSpan.Zero) Thread.Sleep(Latency);
                SysExReceived?.Invoke(msg);
            }
        }
        catch (ObjectDisposedException) { }
    }

    public void Dispose() => _outbox.CompleteAdding();
}
