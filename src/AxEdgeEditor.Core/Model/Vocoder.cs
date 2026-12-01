namespace AxEdgeEditor.Core.Model;

/// <summary>
/// [Program Vocoder] (8 bytes) – offsets from the MIDI Implementation. The carrier (the instrument sound the mic
/// shapes) is the program's fifth part: [Program Tone 5], [Program Zone 5], [Program EQ 5].
/// </summary>
public sealed class VocoderBlock(BlockData block)
{
    public static readonly string[] EnvelopeLabels = ["SHARP", "SOFT", "LONG"];
    /// <summary>Mic HPF values 1–13 in Hz; 0 = BYPASS.</summary>
    public static readonly int[] MicHpfFrequencies = [0, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000];

    public BlockData Block { get; } = block;

    public bool Switch { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    /// <summary>Output level of the vocoded sound.</summary>
    public int Level { get => Block.Get(0x01); set => Block.Set(0x01, value); }
    // 00 02 is "reserved" in the MIDI Implementation and left untouched. The panel's vocoder Pan is the carrier's
    // part pan ([Program Tone 5] 00 04) – checked on the unit.
    /// <summary>0 SHARP (voice), 1 SOFT (instrument), 2 LONG (vintage, long decay).</summary>
    public int Envelope { get => Math.Min(Block.Get(0x03), 2); set => Block.Set(0x03, value, 0, 2); }
    /// <summary>Input level of the carrier (instrument) sound.</summary>
    public int CarrierLevel { get => Block.Get(0x04); set => Block.Set(0x04, value); }
    public int MicSens { get => Block.Get(0x05); set => Block.Set(0x05, value); }
    /// <summary>How much of the (high-passed) mic sound is mixed into the output.</summary>
    public int MicMixLevel { get => Block.Get(0x06); set => Block.Set(0x06, value); }
    /// <summary>0 = BYPASS, 1–13 = 1 kHz … 16 kHz.</summary>
    public int MicHpf { get => Math.Min(Block.Get(0x07), 13); set => Block.Set(0x07, value, 0, 13); }
}
