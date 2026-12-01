using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// The unit's system settings: all 6 blocks of the System area (00 00 00 00) with typed views. These apply to the whole
/// instrument, not to one program; a program decides per controller / effect whether it uses its own or these (PRG / SYS).
/// </summary>
public sealed class SystemData
{
    private readonly Dictionary<string, BlockData> _blocks;

    public event Action<ByteChange>? Changed;

    public SystemData(IEnumerable<BlockData> blocks)
    {
        _blocks = blocks.ToDictionary(b => b.Def.Name);
        foreach (var def in AxEdgeLayout.System)
            if (!_blocks.ContainsKey(def.Name))
                throw new ArgumentException($"System is missing block '{def.Name}'.");
        foreach (var b in _blocks.Values) b.Changed += c => Changed?.Invoke(c);

        Common = new SystemCommon(_blocks["System Common"]);
        Control = new SystemControl(_blocks["System Control"]);
        Chorus = new ChorusBlock(_blocks["System Chorus"]);
        Reverb = new ReverbBlock(_blocks["System Reverb"]);
        MasterEq = new MasterEq(_blocks["Master EQ"]);
        MasterComp = new MasterComp(_blocks["Master Comp"]);
    }

    public SystemCommon Common { get; }
    public SystemControl Control { get; }
    public ChorusBlock Chorus { get; }
    public ReverbBlock Reverb { get; }
    public MasterEq MasterEq { get; }
    public MasterComp MasterComp { get; }

    public IReadOnlyCollection<BlockData> Blocks => _blocks.Values;
    public BlockData Block(string name) => _blocks[name];

    public SystemData Clone() => new(_blocks.Values.Select(b => b.Clone()));

    public static SystemData FromMessages(IEnumerable<(RolandAddress Address, byte[] Data)> messages)
    {
        var byOffset = messages.ToDictionary(m => m.Address.Value - AxEdgeMap.System.Value, m => m.Data);
        return new SystemData(AxEdgeLayout.System.Select(def =>
            byOffset.TryGetValue(def.Offset.Value, out var data)
                ? new BlockData(def, (byte[])data.Clone())
                : throw new InvalidDataException($"Missing system block {def.Name} at offset {def.Offset}.")));
    }

    public IEnumerable<(RolandAddress Address, byte[] Data)> ToMessages() =>
        AxEdgeLayout.System.Select(def => (AxEdgeMap.System + def.Offset, (byte[])_blocks[def.Name].Data.Clone()));

    /// <summary>Names of the blocks whose bytes differ from <paramref name="other"/>.</summary>
    public IReadOnlyList<string> ChangedBlocks(SystemData other) =>
        AxEdgeLayout.System.Where(d => !_blocks[d.Name].Data.AsSpan().SequenceEqual(other._blocks[d.Name].Data)).Select(d => d.Name).ToList();
}

/// <summary>[System Common] (0x16 bytes).</summary>
public sealed class SystemCommon(BlockData block)
{
    public BlockData Block { get; } = block;

    /// <summary>Master tune in tenths of a cent, −1000…+1000 (stored 24–2024 in 4 nibbles). 0 = A4 440 Hz.</summary>
    public int MasterTune { get => Block.GetNibbles(0x00, 4) - 1024; set => Block.SetNibbles(0x00, 4, value + 1024, 24, 2024); }
    /// <summary>A4 frequency for <see cref="MasterTune"/>.</summary>
    public double MasterTuneHz => 440 * Math.Pow(2, MasterTune / 10.0 / 1200);
    /// <summary>−24…+24 semitones (stored 40–88).</summary>
    public int MasterKeyShift { get => Block.Get(0x04) - 64; set => Block.Set(0x04, value + 64, 40, 88); }
    public bool ScaleTuneSwitch { get => Block.Get(0x05) != 0; set => Block.Set(0x05, value ? 1 : 0); }
    /// <summary>0–15 = channel 1–16, 16 = OFF.</summary>
    public int ProgramControlChannel { get => Block.Get(0x06); set => Block.Set(0x06, value, 0, 16); }
    /// <summary>0–9 = channel 1–10.</summary>
    public int BasicChannel { get => Block.Get(0x07); set => Block.Set(0x07, value, 0, 9); }
    public bool RemoteKeyboard { get => Block.Get(0x08) != 0; set => Block.Set(0x08, value ? 1 : 0); }
    /// <summary>0 = SYS, 1 = PRG: whether System Control 1–4 come from the system or the program.</summary>
    public int ControlSourceSelect { get => Block.Get(0x09); set => Block.Set(0x09, value, 0, 1); }
    /// <summary>System Control Source 1–4: 0 OFF, CC01–CC31, CC33–CC95, BEND, AFT (0–96).</summary>
    public int ControlSource(int n) => Block.Get(0x0A + n - 1);
    public void SetControlSource(int n, int value) => Block.Set(0x0A + n - 1, value, 0, 96);
    /// <summary>20–250 BPM (2 nibbles at 00 0E).</summary>
    public int Tempo { get => Block.GetNibbles(0x0E, 2); set => Block.SetNibbles(0x0E, 2, value, 20, 250); }
    /// <summary>0 = PRG (each program's tempo), 1 = SYS (this tempo for all).</summary>
    public int TempoSource { get => Block.Get(0x10); set => Block.Set(0x10, value, 0, 1); }
    public bool ReceiveProgramChange { get => Block.Get(0x11) != 0; set => Block.Set(0x11, value ? 1 : 0); }
    public bool ReceiveBankSelect { get => Block.Get(0x12) != 0; set => Block.Set(0x12, value ? 1 : 0); }
    /// <summary>Mic noise suppressor.</summary>
    public bool NoiseSuppressorSwitch { get => Block.Get(0x13) != 0; set => Block.Set(0x13, value ? 1 : 0); }
    public int NoiseSuppressorThreshold { get => Block.Get(0x14); set => Block.Set(0x14, value); }
    public int NoiseSuppressorRelease { get => Block.Get(0x15); set => Block.Set(0x15, value); }

    /// <summary>Labels of the System Control Source values (no CC32 – it is the bank select LSB).</summary>
    public static IReadOnlyList<string> ControlSourceLabels { get; } =
        new[] { "OFF" }.Concat(Enumerable.Range(1, 95).Where(cc => cc != 32).Select(cc => $"CC{cc:00}")).Concat(["BEND", "AFT"]).ToList();
}

/// <summary>[System Control] (0x19 bytes): MIDI transmit, keyboard velocity and the system's controller functions.</summary>
public sealed class SystemControl(BlockData block)
{
    public const int ButtonCount = 7;

    public BlockData Block { get; } = block;

    public bool TransmitProgramChange { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    public bool TransmitBankSelect { get => Block.Get(0x01) != 0; set => Block.Set(0x01, value ? 1 : 0); }
    /// <summary>0 = REAL (as played), 1–127 fixed.</summary>
    public int KeyboardVelocity { get => Block.Get(0x02); set => Block.Set(0x02, value); }
    /// <summary>0 LIGHT, 1 MEDIUM, 2 HEAVY.</summary>
    public int VelocityCurve { get => Math.Min(Block.Get(0x03), 2); set => Block.Set(0x03, value, 0, 2); }
    /// <summary>−10…+9 (stored 54–73).</summary>
    public int VelocityCurveOffset { get => Math.Clamp(Block.Get(0x04) - 64, -10, 9); set => Block.Set(0x04, value + 64, 54, 73); }

    /// <summary>Same function lists as the program's (buttons 0–115, the rest 0–100).</summary>
    public int ButtonFunction(int button) => Block.Get(0x05 + button - 1);
    public void SetButtonFunction(int button, int value) => Block.Set(0x05 + button - 1, value, 0, 115);
    /// <summary>0 = LATCH, 1 = MOMENTARY.</summary>
    public int ButtonMode(int button) => Block.Get(0x0C + button - 1);
    public void SetButtonMode(int button, int value) => Block.Set(0x0C + button - 1, value, 0, 1);
    public int ModBarFunction { get => Block.Get(0x13); set => Block.Set(0x13, value, 0, 100); }
    public int RibbonPositionFunction { get => Block.Get(0x14); set => Block.Set(0x14, value, 0, 99); }
    public int RibbonPressureFunction { get => Block.Get(0x15); set => Block.Set(0x15, value, 0, 100); }
    public int KnobFunction { get => Block.Get(0x16); set => Block.Set(0x16, value, 0, 100); }
    public int PedalFunction { get => Block.Get(0x17); set => Block.Set(0x17, value, 0, 100); }
    /// <summary>0 = STANDARD, 1 = REVERSE.</summary>
    public int PedalPolarity { get => Block.Get(0x18); set => Block.Set(0x18, value, 0, 1); }
}

/// <summary>[Master EQ] (0x0F bytes): a 5-band EQ on the whole instrument.</summary>
public sealed class MasterEq(BlockData block) : IEqResponse
{
    public BlockData Block { get; } = block;

    public const int BandCount = 5; // low, mid 1–3, high

    /// <summary>−24…+24 dB (stored 40–88).</summary>
    public int InputGain { get => Block.Get(0x00) - 64; set => Block.Set(0x00, value + 64, 40, 88); }
    /// <summary>Band 0 = low, 1–3 = mid 1–3, 4 = high; −24…+24 dB.</summary>
    public int Gain(int band) => Block.Get(0x01 + band) - 64;
    public void SetGain(int band, int value) => Block.Set(0x01 + band, value + 64, 40, 88);
    /// <summary>Index into <see cref="PartEq.Frequencies"/> (0–29).</summary>
    public int Frequency(int band) => Math.Min(Block.Get(0x06 + band), 29);
    public void SetFrequency(int band, int value) => Block.Set(0x06 + band, value, 0, 29);
    /// <summary>Mid 1–3 only: index into <see cref="PartEq.QValues"/> (0–5).</summary>
    public int MidQ(int mid) => Math.Min(Block.Get(0x0B + mid - 1), 5);
    public void SetMidQ(int mid, int value) => Block.Set(0x0B + mid - 1, value, 0, 5);
    public bool Switch { get => Block.Get(0x0E) != 0; set => Block.Set(0x0E, value ? 1 : 0); }

    /// <summary>Approximate response (low shelf, three peaks, high shelf) – for drawing only.</summary>
    public double ResponseDb(double hz)
    {
        if (!Switch) return 0;
        const double fs = 44100;
        double Hz(int band) => PartEq.Frequencies[Frequency(band)];
        var db = InputGain + Biquad.ShelfDb(hz, Hz(0), Gain(0), fs, low: true) + Biquad.ShelfDb(hz, Hz(4), Gain(4), fs, low: false);
        for (var m = 1; m <= 3; m++) db += Biquad.PeakDb(hz, Hz(m), Gain(m), PartEq.QValues[MidQ(m)], fs);
        return db;
    }
}

/// <summary>[Master Comp] (0x15 bytes): a 3-band compressor on the whole instrument.</summary>
public sealed class MasterComp(BlockData block)
{
    public BlockData Block { get; } = block;

    public static readonly string[] RatioLabels = ["1:1", "2:1", "3:1", "4:1", "8:1", "16:1", "32:1", "INF:1"];
    /// <summary>Split frequencies 0–30, in Hz.</summary>
    public static readonly int[] SplitFrequencies =
    [
        16, 20, 25, 31, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600,
        2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000,
    ];

    public bool Switch { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    public int SplitLow { get => Math.Min(Block.Get(0x13), 30); set => Block.Set(0x13, value, 0, 30); }
    public int SplitHigh { get => Math.Min(Block.Get(0x14), 30); set => Block.Set(0x14, value, 0, 30); }

    /// <summary>Band 0 = low, 1 = mid, 2 = high.</summary>
    public CompBand Band(int band) => new(Block, 0x01 + band * 6);
}

/// <summary>One band of the master compressor (6 bytes).</summary>
public readonly struct CompBand(BlockData block, int offset)
{
    /// <summary>0–100: 0 = 0.1 ms, n = n ms.</summary>
    public int Attack { get => block.Get(offset); set => block.Set(offset, value, 0, 100); }
    /// <summary>0–99 → 10–1000 ms.</summary>
    public int Release { get => block.Get(offset + 1); set => block.Set(offset + 1, value, 0, 99); }
    /// <summary>−60…0 dB (stored 4–64).</summary>
    public int Threshold { get => Math.Clamp(block.Get(offset + 2) - 64, -60, 0); set => block.Set(offset + 2, value + 64, 4, 64); }
    /// <summary>Index into <see cref="MasterComp.RatioLabels"/>.</summary>
    public int Ratio { get => Math.Min(block.Get(offset + 3), 7); set => block.Set(offset + 3, value, 0, 7); }
    /// <summary>0–30 dB.</summary>
    public int Knee { get => block.Get(offset + 4); set => block.Set(offset + 4, value, 0, 30); }
    /// <summary>Output gain in half dB, −48…+48 = −24.0…+24.0 dB (stored 16–112).</summary>
    public int GainHalfDb { get => block.Get(offset + 5) - 64; set => block.Set(offset + 5, value + 64, 16, 112); }

    public static string AttackLabel(int v) => v == 0 ? "0.1 ms" : $"{v} ms";
    public static string ReleaseLabel(int v) => $"{(v + 1) * 10} ms";
}

/// <summary>Anything whose EQ curve can be drawn.</summary>
public interface IEqResponse
{
    bool Switch { get; }
    double ResponseDb(double hz);
}
