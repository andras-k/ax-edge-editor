using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Device;

/// <summary>
/// Connection to a unit (real or virtual) for the editor.
/// Reads always go through <see cref="AxEdgeReader"/> (read-only guard).
/// Writes (DT1) are only possible when <see cref="WritesEnabled"/> is true – off by default for real hardware.
/// </summary>
public sealed class AxEdgeSession : IDisposable
{
    private readonly IMidiTransport _transport;
    private readonly AxEdgeReader _reader;
    private readonly Lock _gate = new();

    public string Name => _transport.Name;
    public bool IsVirtual => _transport is VirtualAxEdge;
    /// <summary>The simulated unit behind a virtual session (tools and tests drive it, e.g. to "play" notes).</summary>
    public VirtualAxEdge? VirtualUnit => _transport as VirtualAxEdge;

    /// <summary>When false every write method throws <see cref="WriteBlockedException"/>.</summary>
    public bool WritesEnabled { get; set; }

    /// <summary>Notes and controllers the unit sends (what is being played) – when the connection reports them.</summary>
    public event Action<MidiChannelMessage>? ChannelMessage;

    public AxEdgeSession(IMidiTransport transport, bool writesEnabled)
    {
        _transport = transport;
        if (transport is IMidiNoteSource notes) notes.ChannelMessage += m => ChannelMessage?.Invoke(m);
        _reader = new AxEdgeReader(transport);
        WritesEnabled = writesEnabled;
    }

    public IdentityReply? Identify()
    {
        lock (_gate) return _reader.RequestIdentity();
    }

    /// <param name="progress">Called after each block with (blocks done, blocks total).</param>
    public ProgramData ReadProgram(int number, Action<int, int>? progress = null) =>
        ReadProgramAt(AxEdgeMap.UserProgram(number), progress);

    /// <summary>
    /// Only the given blocks of User Program <paramref name="number"/> (e.g. <see cref="AxEdgeLayout.ProgramSummaryBlocks"/>);
    /// the others are zeros. One request per block, the MIDI line is held per block.
    /// </summary>
    public ProgramData ReadProgramBlocks(int number, IReadOnlyCollection<string> names, CancellationToken ct = default)
    {
        var baseAddress = AxEdgeMap.UserProgram(number);
        var blocks = new List<BlockData>(names.Count);
        foreach (var def in AxEdgeLayout.Program.Where(d => names.Contains(d.Name)))
        {
            ct.ThrowIfCancellationRequested();
            lock (_gate) blocks.Add(new BlockData(def, _reader.Read(baseAddress + def.Offset, def.Size)));
        }
        return ProgramData.Partial(blocks);
    }

    public ProgramData ReadTemporaryProgram() => ReadProgramAt(AxEdgeMap.TemporaryProgram, null);

    /// <summary>The system settings (6 blocks at 00 00 00 00).</summary>
    public SystemData ReadSystem(Action<int, int>? progress = null)
    {
        var layout = AxEdgeLayout.System;
        var blocks = new List<BlockData>(layout.Count);
        foreach (var def in layout)
        {
            lock (_gate) blocks.Add(new BlockData(def, _reader.Read(AxEdgeMap.System + def.Offset, def.Size)));
            progress?.Invoke(blocks.Count, layout.Count);
        }
        return new SystemData(blocks);
    }

    /// <summary>All 26 blocks, pipelined (~1.0 s over Bluetooth instead of ~2.4 s one by one).</summary>
    private ProgramData ReadProgramAt(RolandAddress baseAddress, Action<int, int>? progress) =>
        new(ReadLayout(baseAddress, AxEdgeLayout.Program, progress));

    /// <summary>Every block of <paramref name="layout"/> under <paramref name="baseAddress"/>, pipelined in windows.</summary>
    private List<BlockData> ReadLayout(RolandAddress baseAddress, IReadOnlyList<BlockDef> layout, Action<int, int>? progress)
    {
        var data = ReadPipelined(layout.Select(d => (baseAddress + d.Offset, d.Size)).ToList(), progress);
        return layout.Select((def, i) => new BlockData(def, data[i])).ToList();
    }

    private readonly Dictionary<int, ToneData> _toneCache = [];

    /// <summary>
    /// All blocks of User Tone <paramref name="number"/>. Tones only change through this session
    /// (<see cref="SaveToneVerified"/> updates the cache), so a tone read once is served from memory afterwards
    /// (tones are 33 blocks – about 3 s each over Bluetooth). Returns a copy the caller may edit.
    /// </summary>
    /// <param name="fromUnit">Skip the cache (e.g. for the safety copy before a tone is overwritten).</param>
    public ToneData ReadTone(int number, Action<int, int>? progress = null, bool fromUnit = false)
    {
        lock (_toneCache)
            if (!fromUnit && _toneCache.TryGetValue(number, out var cached)) return cached.Clone();
        var blocks = ReadLayout(AxEdgeMap.UserTone(number), AxEdgeLayout.Tone, progress);
        var tone = new ToneData(blocks);
        lock (_toneCache) _toneCache[number] = tone;
        return tone.Clone();
    }

    /// <summary>The tone part <paramref name="part"/> (1–5) of the Temporary Program currently plays, with any unsaved edits.</summary>
    public ToneData ReadTemporaryTone(int part, Action<int, int>? progress = null) =>
        new(ReadLayout(AxEdgeMap.TemporaryTone(part), AxEdgeLayout.Tone, progress));

    /// <summary>How many requests are sent at once by <see cref="ReadPipelined"/> (no losses seen with 64 on the unit).</summary>
    public int PipelineWindow { get; set; } = 32;

    /// <summary>
    /// Many small reads, sent <see cref="PipelineWindow"/> at a time without waiting for each reply (see
    /// <see cref="AxEdgeReader.ReadMany"/>). The MIDI line is held per window, so live edit can slip in between.
    /// </summary>
    /// <param name="progress">(requests done, total) after each window.</param>
    public byte[][] ReadPipelined(IReadOnlyList<(RolandAddress Address, RolandAddress Size)> requests,
        Action<int, int>? progress = null, CancellationToken ct = default)
    {
        var result = new byte[requests.Count][];
        for (var start = 0; start < requests.Count; start += PipelineWindow)
        {
            ct.ThrowIfCancellationRequested();
            var window = requests.Skip(start).Take(PipelineWindow).ToList();
            byte[][] part;
            lock (_gate) part = _reader.ReadMany(window);
            part.CopyTo(result, start);
            progress?.Invoke(start + window.Count, requests.Count);
        }
        return result;
    }

    /// <summary>Name and category of the given user tones, pipelined.</summary>
    public List<ToneInfo> ReadToneInfos(IReadOnlyList<int> numbers, Action<int, int>? progress = null, CancellationToken ct = default)
    {
        var data = ReadPipelined(numbers.Select(n => (AxEdgeMap.UserTone(n), AxEdgeMap.ToneNameAndCategorySize)).ToList(), progress, ct);
        return numbers.Select((n, i) => new ToneInfo(n, AxEdgeMap.DecodeName(data[i]), data[i][AxEdgeMap.NameLength])).ToList();
    }

    public ToneInfo ReadToneInfo(int number)
    {
        lock (_gate)
        {
            var slot = _reader.ReadUserToneName(number);
            return new ToneInfo(number, slot.Name, slot.Category ?? 0);
        }
    }

    /// <summary>Full read of user memory: all programs (every block) and every tone's name/category.</summary>
    public Library ReadLibrary(IProgress<BackupProgress>? progress = null, CancellationToken ct = default)
    {
        var programs = new List<ProgramSlot>(AxEdgeMap.UserProgramCount);
        for (var n = 1; n <= AxEdgeMap.UserProgramCount; n++)
        {
            ct.ThrowIfCancellationRequested();
            var data = ReadProgram(n);
            programs.Add(new ProgramSlot(n, data));
            progress?.Report(new BackupProgress("Programs", n, AxEdgeMap.UserProgramCount, data.Name));
        }

        var tones = new List<ToneInfo>(AxEdgeMap.UserToneCount);
        for (var n = 1; n <= AxEdgeMap.UserToneCount; n++)
        {
            ct.ThrowIfCancellationRequested();
            var info = ReadToneInfo(n);
            tones.Add(info);
            progress?.Report(new BackupProgress("Tones", n, AxEdgeMap.UserToneCount, info.Name));
        }

        var id = Identify();
        return new Library
        {
            Programs = programs, Tones = tones, Source = Name,
            Firmware = id is null ? null : Convert.ToHexString(id.SoftwareRevision),
        };
    }

    /// <summary>Names of the installed expansions ("EXZ009:SymphStr|EXZ013:GrandPno"), to tell whether a cached
    /// <see cref="WaveList"/> is still current. Works in read-only mode (list queries change nothing).</summary>
    public string ReadExpansionSignature() => string.Join("|", ReadExpansions().Select(e => $"{e.Id}:{e.ShortName}"));

    private List<(int Slot, string Id, string ShortName, string LongName)> ReadExpansions()
    {
        lock (_gate)
        {
            var count = _reader.Query(ListQueries.SlotCount(), ListQueries.SlotCountReply, (_, _) => true)
                .Select(ListQueries.ParseSlotCount).FirstOrDefault();
            if (count == 0) return [];
            return _reader.Query(ListQueries.SlotNames(count), ListQueries.SlotNameReply,
                    (d, all) => ListQueries.IsEndRecord(d) || all.Count >= count)
                .Select(ListQueries.ParseSlot).OfType<(int, string, string, string)>().ToList();
        }
    }

    /// <summary>
    /// Every PCM wave the unit has – INT-A, INT-B, INT-C and the installed expansions – with names, the way Roland's
    /// own editor app asks for them. About 2000 names; over Bluetooth this takes a little while.
    /// </summary>
    /// <param name="progress">(waves read, waves total).</param>
    public WaveList ReadWaveList(Action<int, int>? progress = null, CancellationToken ct = default)
    {
        var expansions = ReadExpansions();
        var sources = new List<(bool Expansion, int Slot, string Label, string Description, int FallbackType, int FallbackId)>
        {
            (false, 0, "INT-A", "", WaveBank.Internal, 10),
            (false, 1, "INT-B", "", WaveBank.Internal, 8),
            (false, 2, "INT-C", "", WaveBank.Internal, 11),
        };
        foreach (var e in expansions)
            sources.Add((true, e.Slot, $"{e.Id}", $"{e.ShortName} – {e.LongName}".Trim(' ', '–'), WaveBank.Expansion,
                int.TryParse(e.Id.AsSpan(3), out var n) ? 1000 + n : 1000));

        // the unit answers a name request for the bank it was last asked to count, so count right before the names
        // (and once up front, for the progress total)
        int Count((bool Expansion, int Slot, string, string, int, int) source)
        {
            lock (_gate)
                return _reader.Query(ListQueries.WaveCount(source.Expansion, source.Slot), ListQueries.WaveCountReply, (_, _) => true)
                    .Select(ListQueries.ParseWaveCount).FirstOrDefault();
        }
        var counts = sources.Select(s => { ct.ThrowIfCancellationRequested(); return Count(s); }).ToList();

        var total = counts.Sum();
        var done = 0;
        var banks = new List<WaveBank>();
        for (var i = 0; i < sources.Count; i++)
        {
            var source = sources[i];
            var count = counts[i];
            if (count == 0) continue;
            var waves = new Dictionary<int, (int GroupId, string Name)>();
            // over Bluetooth a record can get lost now and then: ask again for the bank and fill the gaps
            for (var attempt = 0; attempt < 3 && waves.Count < count; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                if (attempt > 0 || i > 0) Count(source);
                var before = waves.Count;
                List<byte[]> records;
                lock (_gate)
                    records = _reader.Query(ListQueries.WaveNames(source.Expansion, source.Slot, count), ListQueries.WaveNameReply,
                        (d, all) =>
                        {
                            if (attempt == 0) progress?.Invoke(done + all.Count, total);
                            return ListQueries.IsEndRecord(d) || all.Count >= count;
                        });
                foreach (var w in records.Select(ListQueries.ParseWave).OfType<(int Group, int Slot, int GroupId, int Index, string Name)>())
                    waves.TryAdd(w.Index + 1, (w.GroupId, w.Name));
                if (waves.Count < count)
                    Diagnostics.Log.Warn("Session", $"wave list {source.Label}: {waves.Count} of {count} names (attempt {attempt + 1}, +{waves.Count - before})");
            }
            var groupId = waves.Count > 0 ? waves.Values.First().GroupId : source.FallbackId;
            banks.Add(new WaveBank(source.FallbackType, groupId, source.Label, source.Description,
                waves.OrderBy(w => w.Key).Select(w => new WaveEntry(w.Key, w.Value.Name)).ToList()));
            done += count;
            progress?.Invoke(done, total);
        }
        return new WaveList(banks, string.Join("|", expansions.Select(e => $"{e.Id}:{e.ShortName}")));
    }

    /// <summary>
    /// The tones of every installed expansion (EXZ), with the Bank Select/Program Change a part uses to play them, the
    /// way Roland's own editor app lists them. A list query: works in read-only mode and changes nothing.
    /// </summary>
    /// <param name="progress">(tones read, tones total).</param>
    public ExpansionToneList ReadExpansionTones(Action<int, int>? progress = null, CancellationToken ct = default)
    {
        var expansions = ReadExpansions();

        // like the wave list: the unit answers a name request for the bank it was last asked to count
        int Count(int slot)
        {
            lock (_gate)
                return _reader.Query(ListQueries.ToneCount(ListQueries.ExpansionTones, slot), ListQueries.ToneCountReply, (_, _) => true)
                    .Select(ListQueries.ParseToneCount).FirstOrDefault();
        }
        var counts = expansions.Select(e => { ct.ThrowIfCancellationRequested(); return Count(e.Slot); }).ToList();

        var total = counts.Sum();
        var done = 0;
        var banks = new List<ExpansionToneBank>();
        for (var i = 0; i < expansions.Count; i++)
        {
            var e = expansions[i];
            var count = counts[i];
            var tones = new Dictionary<ToneRef, (string Name, int? Category)>();
            for (var attempt = 0; attempt < 3 && tones.Count < count; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                if (attempt > 0 || i > 0) Count(e.Slot);
                List<byte[]> records;
                lock (_gate)
                    records = _reader.Query(ListQueries.ToneNames(ListQueries.ExpansionTones, e.Slot, count), ListQueries.ToneNameReply,
                        (d, all) =>
                        {
                            if (attempt == 0) progress?.Invoke(done + all.Count, total);
                            return ListQueries.IsEndRecord(d) || all.Count >= count;
                        });
                if (attempt == 0 && records.FirstOrDefault() is { } first)
                    Diagnostics.Log.Info("Session", $"expansion tone list {e.Id}: {count} tones, first record {Convert.ToHexString(first)}");
                foreach (var t in records.Select(ListQueries.ParseTone).OfType<(int Group, int Slot, int? Category, ToneRef Tone, string Name)>())
                    tones.TryAdd(t.Tone, (t.Name, t.Category));
                if (tones.Count < count)
                    Diagnostics.Log.Warn("Session", $"expansion tone list {e.Id}: {tones.Count} of {count} names (attempt {attempt + 1})");
            }
            var list = tones.OrderBy(t => t.Key.Msb).ThenBy(t => t.Key.Lsb).ThenBy(t => t.Key.Pc)
                .Select((t, n) => new ExpansionTone(n + 1, t.Key, t.Value.Name, t.Value.Category ?? -1)).ToList();
            banks.Add(new ExpansionToneBank(e.Id, e.ShortName, e.LongName, list));
            done += count;
            progress?.Invoke(done, total);
        }
        return new ExpansionToneList(banks, string.Join("|", expansions.Select(e => $"{e.Id}:{e.ShortName}")));
    }

    public const int PresetToneCount = 1296;

    /// <summary>
    /// Names and categories of the preset tones. The address map has no preset tone area, so each preset is put into
    /// part 1 of the Temporary Program and its name is read from the Temporary Tone. Nothing is stored; part 1's tone
    /// is restored at the end. Needs writes enabled.
    /// </summary>
    public List<ToneInfo> ReadPresetTones(int from = 1, int to = PresetToneCount,
        IProgress<BackupProgress>? progress = null, CancellationToken ct = default)
    {
        var temp = ReadTemporaryProgram();
        var part = temp.Parts[0];
        var original = part.Tone;
        var toneBlock = new ByteChange(part.ToneBlock.Def.Name, 0, 3);
        var result = new List<ToneInfo>();
        try
        {
            string? previous = null;
            for (var n = from; n <= to; n++)
            {
                ct.ThrowIfCancellationRequested();
                part.Tone = ToneRef.Preset(n);
                WriteTemporary(temp, toneBlock);
                var (name, category) = ReadTemporaryToneName(1);
                // the unit may still answer with the previous tone; neighbours rarely share a name, so re-check
                for (var retry = 0; retry < 3 && name == previous; retry++)
                {
                    Thread.Sleep(60);
                    (name, category) = ReadTemporaryToneName(1);
                }
                previous = name;
                result.Add(new ToneInfo(n, name, category));
                progress?.Report(new BackupProgress("Presets", n - from + 1, to - from + 1, name));
            }
        }
        finally
        {
            part.Tone = original;
            try { WriteTemporary(temp, toneBlock); } catch (Exception ex) { Diagnostics.Log.Error("Session", "restoring part 1 tone failed", ex); }
        }
        return result;
    }

    private (string Name, int Category) ReadTemporaryToneName(int part)
    {
        lock (_gate)
        {
            var data = _reader.Read(AxEdgeMap.TemporaryTone(part), AxEdgeMap.ToneNameAndCategorySize);
            return (AxEdgeMap.DecodeName(data), data[AxEdgeMap.NameLength]);
        }
    }

    // ---------------- writes (gated) ----------------

    /// <summary>Selects a user program on the unit (writes [Setup]); afterwards the Temporary Program holds it.</summary>
    public void SelectProgram(int number)
    {
        var pc = (number - 1) % 128;
        var lsb = (number - 1) / 128;
        Write(AxEdgeMap.Setup, [84, (byte)lsb, (byte)pc]);
    }

    /// <summary>Live edit: sends the changed bytes to the Temporary Program (audible, not stored).</summary>
    public void WriteTemporary(ProgramData program, ByteChange change)
    {
        var (address, data) = program.Slice(AxEdgeMap.TemporaryProgram, change);
        Write(address, data);
    }

    /// <summary>Live edit of a tone: sends the changed bytes to the Temporary Tone of <paramref name="part"/> (audible, not stored).</summary>
    public void WriteTemporaryTone(int part, ToneData tone, ByteChange change)
    {
        var (address, data) = tone.Slice(AxEdgeMap.TemporaryTone(part), change);
        Write(address, data);
    }

    /// <summary>
    /// Stores a tone into User Tone <paramref name="number"/> and reads it back; throws <see cref="IOException"/> when a
    /// block differs. The caller is responsible for backing up the slot first.
    /// </summary>
    /// <param name="progress">(done, total) over writing and reading back all blocks.</param>
    public void SaveToneVerified(int number, ToneData tone, Action<int, int>? progress = null)
    {
        var count = AxEdgeLayout.Tone.Count;
        var written = 0;
        foreach (var (address, data) in tone.ToMessages(AxEdgeMap.UserTone(number)))
        {
            Write(address, data);
            progress?.Invoke(++written, count * 2);
        }
        var check = ReadTone(number, (done, _) => progress?.Invoke(count + done, count * 2), fromUnit: true);
        foreach (var block in tone.Blocks)
            if (!block.Data.AsSpan().SequenceEqual(check.Block(block.Def.Name).Data))
            {
                lock (_toneCache) _toneCache.Remove(number);
                throw new IOException($"T{number:000}: verification after writing failed in block {block.Def.Name}");
            }
    }

    /// <summary>Writes only the 16-byte name of User Program <paramref name="number"/> (Program Common 00 00–00 0F).</summary>
    public void RenameProgram(int number, string name)
    {
        var bytes = new byte[AxEdgeMap.NameLength];
        for (var i = 0; i < bytes.Length; i++)
        {
            var c = i < name.Length ? name[i] : ' ';
            bytes[i] = c is >= ' ' and <= '~' ? (byte)c : (byte)'?';
        }
        Write(AxEdgeMap.UserProgram(number), bytes);
    }

    /// <summary>
    /// Stores a program and reads it back; throws <see cref="IOException"/> when a block differs.
    /// The caller is responsible for backing up the slot first.
    /// </summary>
    /// <param name="progress">(done, total) over writing and reading back all blocks.</param>
    public void SaveProgramVerified(int number, ProgramData program, Action<int, int>? progress = null)
    {
        var messages = program.ToMessages(AxEdgeMap.UserProgram(number)).ToList();
        var count = messages.Count;
        var total = count + program.Blocks.Count;
        var written = 0;
        foreach (var (address, data) in messages)
        {
            Write(address, data);
            progress?.Invoke(++written, total);
        }
        var check = ReadProgram(number, (done, _) => progress?.Invoke(count + done, total));
        foreach (var block in program.Blocks.ToList())
        {
            var unit = check.Block(block.Def.Name).Data;
            if (program.IsStandIn(block.Def.Name))
                program.AdoptFromUnit(block.Def.Name, unit); // not written: the slot kept its own
            else if (!block.Data.AsSpan().SequenceEqual(unit))
                throw new IOException($"P{number:000}: verification after writing failed in block {block.Def.Name}");
        }
    }

    /// <summary>
    /// Writes the given system blocks and reads them back; throws <see cref="IOException"/> when one differs.
    /// The caller is responsible for backing up the system settings first.
    /// </summary>
    public void SaveSystemVerified(SystemData system, IReadOnlyCollection<string> blockNames, Action<int, int>? progress = null)
    {
        var defs = AxEdgeLayout.System.Where(d => blockNames.Contains(d.Name)).ToList();
        var total = defs.Count * 2;
        var done = 0;
        foreach (var def in defs)
        {
            Write(AxEdgeMap.System + def.Offset, system.Block(def.Name).Data);
            progress?.Invoke(++done, total);
        }
        foreach (var def in defs)
        {
            byte[] check;
            lock (_gate) check = _reader.Read(AxEdgeMap.System + def.Offset, def.Size);
            if (!check.AsSpan().SequenceEqual(system.Block(def.Name).Data))
                throw new IOException($"System: verification after writing failed in block {def.Name}");
            progress?.Invoke(++done, total);
        }
    }

    /// <summary>Full backup of the unit (system, all programs, all tones) into <paramref name="folder"/>.</summary>
    public BackupManifest Backup(string folder, IProgress<BackupProgress>? progress = null, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var writer = new BackupWriter(_reader) { Cancellation = ct };
            if (progress is not null) writer.Progress += progress.Report;
            var manifest = writer.Run(folder,
                Enumerable.Range(1, AxEdgeMap.UserProgramCount), Enumerable.Range(1, AxEdgeMap.UserToneCount));
            return manifest;
        }
    }

    /// <summary>Stores a whole program into User Program <paramref name="number"/> (every block but stand-ins, see <see cref="ProgramData.LaterBlocks"/>).</summary>
    public void SaveProgram(int number, ProgramData program)
    {
        foreach (var (address, data) in program.ToMessages(AxEdgeMap.UserProgram(number)))
            Write(address, data);
    }

    private void Write(RolandAddress address, byte[] data)
    {
        if (!WritesEnabled)
            throw new WriteBlockedException("Writing to the unit is disabled (read-only mode).");
        var waited = Environment.TickCount64;
        lock (_gate)
        {
            var lockWait = Environment.TickCount64 - waited;
            Diagnostics.Log.Info("Session", $"DT1 {address} {data.Length} B{(lockWait > 100 ? $" (waited {lockWait} ms for the line)" : "")}");
            try
            {
                _transport.SendSysEx(SysExFile.BuildDt1(address, data));
            }
            catch (Exception ex)
            {
                Diagnostics.Log.Error("Session", $"DT1 {address} failed", ex);
                throw;
            }
            if (!IsVirtual) Thread.Sleep(20); // the unit's own pacing between packets
        }
    }

    public void Dispose() => _reader.Dispose();
}
