using System.Collections.Concurrent;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Model;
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
        AddLaterBlocks();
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
            case RolandSysEx.CommandDt1 when ListQueries.IsListQuery(message):
                AnswerListQuery(message);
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

    /// <summary>
    /// What the unit answers to the wave list queries (<see cref="ListQueries"/>). The default is a small made-up
    /// list – the real names are Roland's and are read from the unit, never shipped.
    /// </summary>
    public WaveList Waves { get; set; } = SampleWaves;

    public static WaveList SampleWaves { get; } = new(
    [
        Sample(WaveBank.Internal, 10, "INT-A", "Saw 1", "Saw 2", "Square 1", "Pulse 1", "Triangle", "Sine", "Lead Wave 1", "Pad Wave 1"),
        Sample(WaveBank.Internal, 8, "INT-B", "Piano 1 L", "Piano 1 R", "E.Piano 1", "Clav 1", "Organ 1", "Strings 1 L",
            "Strings 1 R", "Brass 1", "Choir 1", "Flute 1", "Kick 1", "Snr 1", "White Nz"),
        Sample(WaveBank.Internal, 11, "INT-C", "Grand p L", "Grand p R", "Grand f L", "Grand f R"),
        Sample(WaveBank.Expansion, 1001, "EXZ001", "Demo Str L", "Demo Str R", "Demo Pad"),
    ], "EXZ001:DemoExp");

    /// <summary>
    /// What the unit answers to the tone list query for its expansions (index = expansion slot, as in
    /// <see cref="Waves"/>). Made-up names, like the sample waves.
    /// </summary>
    public IReadOnlyList<ExpansionToneBank> ExpansionTones { get; set; } = SampleExpansionTones;

    public static IReadOnlyList<ExpansionToneBank> SampleExpansionTones { get; } =
    [
        new("EXZ001", "DemoExp", "Demo Expansion",
        [
            new(1, new ToneRef(93, 0, 0), "Demo Strings", 24),
            new(2, new ToneRef(93, 0, 1), "Demo Orchestra", 25),
            new(3, new ToneRef(93, 0, 2), "Demo Pad", 36),
            new(4, new ToneRef(93, 0, 3), "Demo Choir", 32),
            new(5, new ToneRef(93, 0, 4), "Demo Pizzicato", 24),
        ]),
    ];

    private static WaveBank Sample(int type, int id, string label, params string[] names) =>
        new(type, id, label, type == WaveBank.Expansion ? "DemoExp – Demo Expansion" : "",
            names.Select((n, i) => new WaveEntry(i + 1, n)).ToList());

    private void AnswerListQuery(byte[] message)
    {
        RolandSysEx.TryParseDt1(message, out var query, out _);
        var data = query!.Data;
        var expansions = Waves.Banks.Where(b => b.GroupType == WaveBank.Expansion).ToList();
        if (query.Address == ListQueries.SlotCountQuery)
        {
            Reply(ListQueries.SlotCountReply, ListQueries.Nibbles(expansions.Count, 2));
        }
        else if (query.Address == ListQueries.SlotNameQuery)
        {
            for (var i = 0; i < expansions.Count; i++)
            {
                var record = new byte[ListQueries.SlotRecordSize];
                ListQueries.Nibbles(i, 2).CopyTo(record, 0);
                var parts = expansions[i].Description.Split(" – ");
                Ascii(expansions[i].Label, 6).CopyTo(record, 7);
                Ascii(parts[0], 8).CopyTo(record, 13);
                Ascii(parts.ElementAtOrDefault(1) ?? "", 24).CopyTo(record, 21);
                Reply(ListQueries.SlotNameReply, record);
            }
            Reply(ListQueries.SlotNameReply, new byte[ListQueries.SlotRecordSize]);
        }
        else if (query.Address == ListQueries.WaveQuery)
        {
            var expansion = data[0] == 1;
            var slot = ListQueries.FromNibbles(data, 1, 2);
            var bank = expansion
                ? expansions.ElementAtOrDefault(slot)
                : Waves.Banks.Where(b => b.GroupType == WaveBank.Internal).ElementAtOrDefault(slot);
            var count = ListQueries.FromNibbles(data, 7, 4);
            if (count == 0)
            {
                Reply(ListQueries.WaveCountReply, [data[0], .. ListQueries.Nibbles(slot, 2), .. ListQueries.Nibbles(bank?.Waves.Count ?? 0, 4)]);
                return;
            }
            foreach (var wave in bank?.Waves ?? [])
            {
                var record = new byte[ListQueries.WaveRecordSize];
                record[0] = data[0];
                ListQueries.Nibbles(slot, 2).CopyTo(record, 1);
                ListQueries.Nibbles(bank!.GroupId, 4).CopyTo(record, 4);
                ListQueries.Nibbles(wave.Number - 1, 4).CopyTo(record, 8);
                Ascii(wave.Name, 12).CopyTo(record, 12);
                Reply(ListQueries.WaveNameReply, record);
            }
            Reply(ListQueries.WaveNameReply, new byte[ListQueries.WaveRecordSize]);
        }
        else if (query.Address == ListQueries.ToneQuery)
        {
            // only the expansions are emulated; user and preset lists come back empty
            var slot = ListQueries.FromNibbles(data, 1, 2);
            var tones = data[0] == ListQueries.ExpansionTones ? ExpansionTones.ElementAtOrDefault(slot)?.Tones ?? [] : [];
            if (ListQueries.FromNibbles(data, 7, 4) == 0)
            {
                Reply(ListQueries.ToneCountReply, [data[0], .. ListQueries.Nibbles(slot, 2), .. ListQueries.Nibbles(tones.Count, 4)]);
                return;
            }
            foreach (var tone in tones)
            {
                var record = new byte[ListQueries.ToneRecordSize];
                record[0] = data[0];
                ListQueries.Nibbles(slot, 2).CopyTo(record, 1);
                record[4] = (byte)tone.Tone.Msb;
                record[5] = (byte)tone.Tone.Lsb;
                record[6] = (byte)tone.Tone.Pc;
                record[7] = (byte)Math.Max(0, tone.Category);
                Ascii(tone.Name, 16).CopyTo(record, 8);
                Reply(ListQueries.ToneNameReply, record);
            }
            Reply(ListQueries.ToneNameReply, new byte[ListQueries.ToneRecordSize]);
        }
    }

    private void Reply(RolandAddress address, byte[] data) => _outbox.Add(SysExFile.BuildDt1(address, data));

    private static byte[] Ascii(string text, int length) =>
        System.Text.Encoding.ASCII.GetBytes(text.PadRight(length)[..length]);

    private void Store(RolandAddress address, byte[] data)
    {
        for (var i = 0; i < data.Length; i++) _memory[address.Value + i] = data[i];
    }

    /// <summary>
    /// A backup made by an older version has no carrier MFX (<see cref="ProgramData.LaterBlocks"/>); the real unit always
    /// has one, so every stored program gets a neutral one.
    /// </summary>
    private void AddLaterBlocks()
    {
        var common = AxEdgeLayout.Program[0];
        for (var n = 1; n <= AxEdgeMap.UserProgramCount; n++)
        {
            var program = AxEdgeMap.UserProgram(n);
            if (Peek(program + common.Offset, 1) is null) continue;
            foreach (var def in AxEdgeLayout.Program.Where(d => ProgramData.LaterBlocks.Contains(d.Name)))
                if (Peek(program + def.Offset, def.Length) is null)
                    Store(program + def.Offset, MfxBlock.InitData());
        }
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
