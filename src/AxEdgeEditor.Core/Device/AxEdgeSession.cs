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

    /// <summary>When false every write method throws <see cref="WriteBlockedException"/>.</summary>
    public bool WritesEnabled { get; set; }

    public AxEdgeSession(IMidiTransport transport, bool writesEnabled)
    {
        _transport = transport;
        _reader = new AxEdgeReader(transport);
        WritesEnabled = writesEnabled;
    }

    public IdentityReply? Identify()
    {
        lock (_gate) return _reader.RequestIdentity();
    }

    public ProgramData ReadProgram(int number) => ReadProgramAt(AxEdgeMap.UserProgram(number));

    public ProgramData ReadTemporaryProgram() => ReadProgramAt(AxEdgeMap.TemporaryProgram);

    private ProgramData ReadProgramAt(RolandAddress baseAddress)
    {
        lock (_gate)
        {
            var blocks = _reader.ReadBlocks(baseAddress, AxEdgeLayout.Program);
            return new ProgramData(blocks.Select(b => new BlockData(b.Def, b.Data)));
        }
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
    public void SaveProgramVerified(int number, ProgramData program)
    {
        SaveProgram(number, program);
        var check = ReadProgram(number);
        foreach (var block in program.Blocks)
            if (!block.Data.AsSpan().SequenceEqual(check.Block(block.Def.Name).Data))
                throw new IOException($"P{number:000}: verification after writing failed in block {block.Def.Name}");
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

    /// <summary>Stores a whole program into User Program <paramref name="number"/> (every block).</summary>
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
