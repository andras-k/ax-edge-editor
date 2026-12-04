using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// One program: all 26 blocks from the address map (part 5, the vocoder carrier, included),
/// with typed views for what the editor shows.
/// </summary>
public sealed class ProgramData
{
    /// <summary>The 4 parts played from the keyboard. The unit's fifth Program Tone/Zone/EQ is the vocoder carrier.</summary>
    public const int PartCount = 4;
    public const int CarrierPartNumber = 5;

    private readonly Dictionary<string, BlockData> _blocks;

    /// <summary>
    /// Blocks the editor didn't read in older versions (<see cref="AxEdgeLayout.CarrierMfx"/>): a program from an older
    /// backup or library has a neutral stand-in for them, which is never written to the unit (the slot keeps its own)
    /// until the block is edited.
    /// </summary>
    public static readonly IReadOnlySet<string> LaterBlocks = new HashSet<string> { AxEdgeLayout.CarrierMfx };

    private readonly HashSet<string> _standIns;

    public event Action<ByteChange>? Changed;

    public ProgramData(IEnumerable<BlockData> blocks) : this(blocks, []) { }

    private ProgramData(IEnumerable<BlockData> blocks, IEnumerable<string> standIns)
    {
        _blocks = blocks.ToDictionary(b => b.Def.Name);
        _standIns = [.. standIns];
        foreach (var def in AxEdgeLayout.Program)
            if (!_blocks.ContainsKey(def.Name))
                throw new ArgumentException($"Program is missing block '{def.Name}'.");
        foreach (var b in _blocks.Values)
            b.Changed += c =>
            {
                _standIns.Remove(c.Block);
                Changed?.Invoke(c);
            };

        Common = new ProgramCommon(_blocks["Program Common"]);
        Parts = Enumerable.Range(1, PartCount)
            .Select(i => new ProgramPart(i, _blocks[$"Program Tone {i}"], _blocks[$"Program Zone {i}"]))
            .ToList();
        // Program MFX 1–4: one per part (part n → MFX n), unless the part follows its tone's own MFX.
        Mfx = Enumerable.Range(1, 4).Select(i => new MfxBlock(_blocks[$"Program MFX {i}"])).ToList();
        CarrierMfx = new MfxBlock(_blocks[AxEdgeLayout.CarrierMfx]);
        Ifx = new MfxBlock(_blocks["Program IFX"]);
        Chorus = new ChorusBlock(_blocks["Program Chorus"]);
        Reverb = new ReverbBlock(_blocks["Program Reverb"]);
        Eq = Enumerable.Range(1, PartCount).Select(i => new PartEq(_blocks[$"Program EQ {i}"])).ToList();
        Arpeggio = new ArpeggioBlock(_blocks["Program Arpeggio"]);
        Carrier = new ProgramPart(CarrierPartNumber, _blocks["Program Tone 5"], _blocks["Program Zone 5"]);
        CarrierEq = new PartEq(_blocks["Program EQ 5"]);
        Vocoder = new VocoderBlock(_blocks["Program Vocoder"]);
    }

    public ProgramCommon Common { get; }
    public IReadOnlyList<ProgramPart> Parts { get; }
    public IReadOnlyList<MfxBlock> Mfx { get; }
    public MfxBlock Ifx { get; }
    public ChorusBlock Chorus { get; }
    public ReverbBlock Reverb { get; }
    public IReadOnlyList<PartEq> Eq { get; }
    public ArpeggioBlock Arpeggio { get; }
    /// <summary>Part 5: the instrument sound the vocoder shapes with the mic.</summary>
    public ProgramPart Carrier { get; }
    public PartEq CarrierEq { get; }
    /// <summary>Program MFX 5: the carrier's effect, unless the carrier follows its tone's own MFX.</summary>
    public MfxBlock CarrierMfx { get; }
    public VocoderBlock Vocoder { get; }
    /// <summary>Parts 1–4 and the carrier – everything that refers to a tone.</summary>
    public IEnumerable<ProgramPart> AllParts => Parts.Append(Carrier);

    public IReadOnlyCollection<BlockData> Blocks => _blocks.Values;
    public BlockData Block(string name) => _blocks[name];

    public string Name
    {
        get => Common.Name;
        set => Common.Name = value;
    }

    /// <summary>
    /// True when <paramref name="name"/> came from an older file without it and holds a stand-in (see <see cref="LaterBlocks"/>).
    /// </summary>
    public bool IsStandIn(string name) => _standIns.Contains(name);

    /// <summary>After saving: a stand-in takes what the unit kept in that slot (no change event – nothing was edited).</summary>
    public void AdoptFromUnit(string name, ReadOnlySpan<byte> data)
    {
        if (!_standIns.Remove(name)) return;
        data.CopyTo(_blocks[name].Data);
    }

    /// <summary>Builds from (address, data) pairs read from the unit or a .syx file. Addresses are relative to <paramref name="baseAddress"/>.</summary>
    public static ProgramData FromMessages(RolandAddress baseAddress, IEnumerable<(RolandAddress Address, byte[] Data)> messages)
    {
        var byOffset = messages.ToDictionary(m => m.Address.Value - baseAddress.Value, m => m.Data);
        return FromBlocks(def => byOffset.GetValueOrDefault(def.Offset.Value));
    }

    /// <summary>
    /// Builds from the data of each block. <paramref name="data"/> may return null for <see cref="LaterBlocks"/>
    /// (a file saved by an older version): they get a neutral stand-in that is not written to the unit.
    /// </summary>
    public static ProgramData FromBlocks(Func<BlockDef, byte[]?> data)
    {
        var standIns = new List<string>();
        var blocks = AxEdgeLayout.Program.Select(def =>
        {
            if (data(def) is { } bytes) return new BlockData(def, (byte[])bytes.Clone());
            if (!LaterBlocks.Contains(def.Name)) throw new InvalidDataException($"Missing block {def.Name} at offset {def.Offset}.");
            standIns.Add(def.Name);
            return new BlockData(def, MfxBlock.InitData());
        }).ToList();
        return new ProgramData(blocks, standIns);
    }

    /// <summary>The DT1 messages that store this program; stand-ins for blocks an older file lacked are left out.</summary>
    public IEnumerable<(RolandAddress Address, byte[] Data)> ToMessages(RolandAddress baseAddress) =>
        AxEdgeLayout.Program.Where(def => !_standIns.Contains(def.Name))
            .Select(def => (baseAddress + def.Offset, (byte[])_blocks[def.Name].Data.Clone()));

    /// <summary>A program from only some of its blocks; the missing ones are zeros (see <see cref="ProgramSlot.IsComplete"/>).</summary>
    public static ProgramData Partial(IEnumerable<BlockData> blocks)
    {
        var known = blocks.ToDictionary(b => b.Def.Name);
        return new ProgramData(AxEdgeLayout.Program.Select(def => known.TryGetValue(def.Name, out var b) ? b : new BlockData(def, new byte[def.Length])));
    }

    public ProgramData Clone() => new(_blocks.Values.Select(b => b.Clone()), _standIns);

    /// <summary>Absolute address of a changed byte range when this program lives at <paramref name="baseAddress"/>.</summary>
    public (RolandAddress Address, byte[] Data) Slice(RolandAddress baseAddress, ByteChange change)
    {
        var block = _blocks[change.Block];
        return (baseAddress + block.Def.Offset + change.Offset, block.Data.AsSpan(change.Offset, change.Length).ToArray());
    }
}

/// <summary>[Program Common] – offsets from the MIDI Implementation.</summary>
public sealed class ProgramCommon(BlockData block)
{
    public BlockData Block { get; } = block;

    public string Name { get => Block.GetAscii(0x00, 16); set => Block.SetAscii(0x00, 16, value); }
    public int Level { get => Block.Get(0x10); set => Block.Set(0x10, value); }
    /// <summary>20–250 BPM, nibbles at 00 11–00 12.</summary>
    public int Tempo { get => Block.GetNibbles(0x11, 2); set => Block.SetNibbles(0x11, 2, value, 20, 250); }
    /// <summary>0 = PRG, 1 = SYS.</summary>
    public int ChorusSource { get => Block.Get(0x13); set => Block.Set(0x13, value, 0, 1); }
    public int ReverbSource { get => Block.Get(0x14); set => Block.Set(0x14, value, 0, 1); }

    public int ButtonFunction(int button) => Block.Get(0x15 + button - 1);
    public void SetButtonFunction(int button, int value) => Block.Set(0x15 + button - 1, value, 0, 115);
    /// <summary>0 = LATCH, 1 = MOMENTARY.</summary>
    public int ButtonMode(int button) => Block.Get(0x1C + button - 1);
    public void SetButtonMode(int button, int value) => Block.Set(0x1C + button - 1, value, 0, 1);
    public int ButtonSource { get => Block.Get(0x23); set => Block.Set(0x23, value, 0, 1); }
    public int ModBarFunction { get => Block.Get(0x24); set => Block.Set(0x24, value, 0, 100); }
    public int ModBarSource { get => Block.Get(0x25); set => Block.Set(0x25, value, 0, 1); }
    public int RibbonPositionFunction { get => Block.Get(0x26); set => Block.Set(0x26, value, 0, 99); }
    public int RibbonPressureFunction { get => Block.Get(0x27); set => Block.Set(0x27, value, 0, 100); }
    public int RibbonSource { get => Block.Get(0x28); set => Block.Set(0x28, value, 0, 1); }
    public int KnobFunction { get => Block.Get(0x29); set => Block.Set(0x29, value, 0, 100); }
    public int KnobSource { get => Block.Get(0x2A); set => Block.Set(0x2A, value, 0, 1); }
    public int PedalFunction { get => Block.Get(0x2B); set => Block.Set(0x2B, value, 0, 100); }
    public int PedalPolarity { get => Block.Get(0x2C); set => Block.Set(0x2C, value, 0, 1); }
    public int PedalSource { get => Block.Get(0x2D); set => Block.Set(0x2D, value, 0, 1); }
}

/// <summary>One part = [Program Tone n] + [Program Zone n].</summary>
public sealed class ProgramPart(int number, BlockData tone, BlockData zone)
{
    public int Number { get; } = number;
    public BlockData ToneBlock { get; } = tone;
    public BlockData ZoneBlock { get; } = zone;

    // ---- [Program Tone] ----
    public int ToneBankMsb { get => ToneBlock.Get(0x00); set => ToneBlock.Set(0x00, value); }
    public int ToneBankLsb { get => ToneBlock.Get(0x01); set => ToneBlock.Set(0x01, value); }
    public int ToneProgramChange { get => ToneBlock.Get(0x02); set => ToneBlock.Set(0x02, value); }

    public ToneRef Tone
    {
        get => new(ToneBankMsb, ToneBankLsb, ToneProgramChange);
        set { ToneBankMsb = value.Msb; ToneBankLsb = value.Lsb; ToneProgramChange = value.Pc; }
    }

    public int Level { get => ToneBlock.Get(0x03); set => ToneBlock.Set(0x03, value); }
    /// <summary>-64 (L64) … +63 (63R); stored 0–127.</summary>
    public int Pan { get => ToneBlock.Get(0x04) - 64; set => ToneBlock.Set(0x04, value + 64); }
    /// <summary>-48 … +48 semitones; stored 16–112.</summary>
    public int CoarseTune { get => ToneBlock.Get(0x05) - 64; set => ToneBlock.Set(0x05, value + 64, 16, 112); }
    /// <summary>-50 … +50 cent; stored 14–114.</summary>
    public int FineTune { get => ToneBlock.Get(0x06) - 64; set => ToneBlock.Set(0x06, value + 64, 14, 114); }
    /// <summary>0 MONO, 1 POLY, 2 TONE.</summary>
    public int MonoPoly { get => ToneBlock.Get(0x07); set => ToneBlock.Set(0x07, value, 0, 2); }
    /// <summary>0 OFF, 1 ON, 2 TONE.</summary>
    public int Legato { get => ToneBlock.Get(0x08); set => ToneBlock.Set(0x08, value, 0, 2); }
    /// <summary>0–24 semitones, 25 = TONE.</summary>
    public int BendRange { get => ToneBlock.Get(0x09); set => ToneBlock.Set(0x09, value, 0, 25); }
    /// <summary>0 OFF, 1 ON, 2 TONE.</summary>
    public int PortamentoSwitch { get => ToneBlock.Get(0x0A); set => ToneBlock.Set(0x0A, value, 0, 2); }
    /// <summary>0–127, 128 = TONE (nibbles at 00 0B–00 0C).</summary>
    public int PortamentoTime { get => ToneBlock.GetNibbles(0x0B, 2); set => ToneBlock.SetNibbles(0x0B, 2, value, 0, 128); }
    public int CutoffOffset { get => ToneBlock.Get(0x0D) - 64; set => ToneBlock.Set(0x0D, value + 64); }
    public int ResonanceOffset { get => ToneBlock.Get(0x0E) - 64; set => ToneBlock.Set(0x0E, value + 64); }
    public int AttackOffset { get => ToneBlock.Get(0x0F) - 64; set => ToneBlock.Set(0x0F, value + 64); }
    public int DecayOffset { get => ToneBlock.Get(0x10) - 64; set => ToneBlock.Set(0x10, value + 64); }
    public int ReleaseOffset { get => ToneBlock.Get(0x11) - 64; set => ToneBlock.Set(0x11, value + 64); }
    /// <summary>-3 … +3; stored 61–67.</summary>
    public int OctaveShift { get => ToneBlock.Get(0x15) - 64; set => ToneBlock.Set(0x15, value + 64, 61, 67); }
    public int ChorusSend { get => ToneBlock.Get(0x17); set => ToneBlock.Set(0x17, value); }
    public int ReverbSend { get => ToneBlock.Get(0x18); set => ToneBlock.Set(0x18, value); }
    /// <summary>0 DRY, 1 IFX.</summary>
    public int OutputAssign { get => ToneBlock.Get(0x19); set => ToneBlock.Set(0x19, value, 0, 1); }
    /// <summary>0 OFF, 1 ON, 2 TONE.</summary>
    public int Unison { get => ToneBlock.Get(0x1C); set => ToneBlock.Set(0x1C, value, 0, 2); }
    /// <summary>ON: the part uses its tone's own MFX instead of the program's MFX for this part.</summary>
    public bool FollowToneMfx { get => ToneBlock.Get(0x1D) != 0; set => ToneBlock.Set(0x1D, value ? 1 : 0); }

    // ---- [Program Zone] ----
    public bool KeyboardSwitch { get => ZoneBlock.Get(0x00) != 0; set => ZoneBlock.Set(0x00, value ? 1 : 0); }
    public bool ArpeggioSwitch { get => ZoneBlock.Get(0x01) != 0; set => ZoneBlock.Set(0x01, value ? 1 : 0); }
    public int KeyLow { get => ZoneBlock.Get(0x02); set => ZoneBlock.Set(0x02, Math.Min(value, KeyHigh)); }
    public int KeyHigh { get => ZoneBlock.Get(0x03); set => ZoneBlock.Set(0x03, Math.Max(value, KeyLow)); }
    public int KeyFadeLow { get => ZoneBlock.Get(0x04); set => ZoneBlock.Set(0x04, value); }
    public int KeyFadeHigh { get => ZoneBlock.Get(0x05); set => ZoneBlock.Set(0x05, value); }
    public int VelocityLow { get => ZoneBlock.Get(0x06); set => ZoneBlock.Set(0x06, Math.Min(value, VelocityHigh), 1, 127); }
    public int VelocityHigh { get => ZoneBlock.Get(0x07); set => ZoneBlock.Set(0x07, Math.Max(value, VelocityLow), 1, 127); }
    public int VelocityFadeLow { get => ZoneBlock.Get(0x08); set => ZoneBlock.Set(0x08, value); }
    public int VelocityFadeHigh { get => ZoneBlock.Get(0x09); set => ZoneBlock.Set(0x09, value); }

    /// <summary>Sets both ends at once without the low ≤ high clamp getting in the way.</summary>
    public void SetKeyRange(int low, int high)
    {
        low = Math.Clamp(low, 0, 127);
        high = Math.Clamp(high, low, 127);
        ZoneBlock.Set(0x02, low);
        ZoneBlock.Set(0x03, high);
    }

    public void SetVelocityRange(int low, int high)
    {
        low = Math.Clamp(low, 1, 127);
        high = Math.Clamp(high, low, 127);
        ZoneBlock.Set(0x06, low, 1, 127);
        ZoneBlock.Set(0x07, high, 1, 127);
    }

    /// <summary>Zone controller switches 00 0A–00 17, in map order.</summary>
    public static readonly string[] ControllerNames =
    [
        "Ribbon position", "Ribbon pressure", "Mod bar", "Pedal", "Knob", "Aftertouch", "Volume knob",
        "Button 1", "Button 2", "Button 3", "Button 4", "Button 5", "Button 6", "Button 7",
    ];

    public bool ControllerEnabled(int index) => ZoneBlock.Get(0x0A + index) != 0;
    public void SetControllerEnabled(int index, bool on) => ZoneBlock.Set(0x0A + index, on ? 1 : 0);
}

/// <summary>Tone selection: Bank Select MSB/LSB + Program Change.</summary>
public readonly record struct ToneRef(int Msb, int Lsb, int Pc)
{
    /// <summary>User Tone 1–256 = MSB 87, LSB 0–1.</summary>
    public int? UserToneNumber => Msb == 87 && Lsb is 0 or 1 ? Lsb * 128 + Pc + 1 : null;

    public bool IsPreset => PresetToneNumber is not null;

    /// <summary>
    /// Preset Tone 1–1296 (MIDI Implementation, Bank Select table):
    /// LSB 64–66 → 1–384, LSB 67 PC 1–75 → 385–459, LSB 85–90 → 460–1227, LSB 91 PC 1–69 → 1228–1296.
    /// </summary>
    public int? PresetToneNumber => (Msb, Lsb) switch
    {
        (87, >= 64 and <= 66) => (Lsb - 64) * 128 + Pc + 1,
        (87, 67) when Pc < 75 => 384 + Pc + 1,
        (87, >= 85 and <= 90) => 459 + (Lsb - 85) * 128 + Pc + 1,
        (87, 91) when Pc < 69 => 1227 + Pc + 1,
        _ => null,
    };

    public static ToneRef User(int number) => new(87, (number - 1) / 128, (number - 1) % 128);

    public static ToneRef Preset(int number) => number switch
    {
        >= 1 and <= 384 => new(87, 64 + (number - 1) / 128, (number - 1) % 128),
        >= 385 and <= 459 => new(87, 67, number - 385),
        >= 460 and <= 1227 => new(87, 85 + (number - 460) / 128, (number - 460) % 128),
        >= 1228 and <= 1296 => new(87, 91, number - 1228),
        _ => throw new ArgumentOutOfRangeException(nameof(number)),
    };

    public override string ToString() => UserToneNumber is { } n
        ? $"T{n:000}"
        : PresetToneNumber is { } p ? $"P{p:0000}" : $"Bank {Msb}/{Lsb} PC {Pc + 1}";
}
