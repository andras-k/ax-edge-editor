namespace AxEdgeEditor.Core.Model;

/// <summary>[Program Arpeggio] (9 bytes) – offsets from the MIDI Implementation. The tempo is the program's (Program Common).</summary>
public sealed class ArpeggioBlock(BlockData block)
{
    /// <summary>Note values of one grid step, in beats (quarter notes).</summary>
    public static readonly double[] GridBeats = [1.0, 0.5, 0.75, 0.25, 0.375, 0.125];
    public static readonly string[] GridLabels = ["1/4", "1/8", "1.5/8", "1/16", "1.5/16", "1/32"];
    public static readonly string[] MotifLabels = ["UP", "DOWN", "UP&DOWN", "RANDOM", "NOTE ORDER"];
    public static readonly string[] ShuffleResolutionLabels = ["16TH", "8TH"];

    public const int MotifUp = 0, MotifDown = 1, MotifUpDown = 2, MotifRandom = 3, MotifNoteOrder = 4;

    public BlockData Block { get; } = block;

    public bool Switch { get => Block.Get(0x00) != 0; set => Block.Set(0x00, value ? 1 : 0); }
    public bool Hold { get => Block.Get(0x01) != 0; set => Block.Set(0x01, value ? 1 : 0); }
    /// <summary>0 UP, 1 DOWN, 2 UP&amp;DOWN, 3 RANDOM, 4 NOTE ORDER.</summary>
    public int Motif { get => Block.Get(0x02); set => Block.Set(0x02, value, 0, 4); }
    /// <summary>How long each note sounds, 0–100 % of a grid step.</summary>
    public int Duration { get => Block.Get(0x03); set => Block.Set(0x03, value, 0, 100); }
    /// <summary>0 = REAL (as played), 1–127 fixed.</summary>
    public int Velocity { get => Block.Get(0x04); set => Block.Set(0x04, value, 0, 127); }
    /// <summary>-3 … +3 octaves; stored 61–67.</summary>
    public int OctaveRange { get => Math.Clamp(Block.Get(0x05) - 64, -3, 3); set => Block.Set(0x05, value + 64, 61, 67); }
    /// <summary>0–100 %; 50 = straight.</summary>
    public int ShuffleRate { get => Block.Get(0x06); set => Block.Set(0x06, value, 0, 100); }
    /// <summary>0 = 16TH, 1 = 8TH.</summary>
    public int ShuffleResolution { get => Block.Get(0x07); set => Block.Set(0x07, value, 0, 1); }
    /// <summary>0 1/4, 1 1/8, 2 1.5/8, 3 1/16, 4 1.5/16, 5 1/32.</summary>
    public int Grid { get => Block.Get(0x08); set => Block.Set(0x08, value, 0, 5); }

    /// <summary>
    /// An approximation of what the arpeggio plays for the held <paramref name="notes"/> (in the order pressed) over
    /// <paramref name="beats"/> beats – for the editor's preview, not a model of the unit's timing.
    /// </summary>
    public IReadOnlyList<ArpNote> Preview(IReadOnlyList<int> notes, double beats = 8, int seed = 7)
    {
        var result = new List<ArpNote>();
        if (notes.Count == 0) return result;
        var sorted = notes.Distinct().Order().ToList();
        var pressed = notes.Distinct().ToList();
        var cycle = Motif switch
        {
            MotifDown => Enumerable.Reverse(sorted).ToList(),
            MotifUpDown => sorted.Count < 2 ? sorted : sorted.Concat(Enumerable.Reverse(sorted).Skip(1).Take(sorted.Count - 2)).ToList(),
            MotifNoteOrder => pressed,
            _ => sorted,
        };
        var random = new Random(seed);
        var step = GridBeats[Math.Clamp(Grid, 0, GridBeats.Length - 1)];
        var swing = ShuffleResolution == 0 ? 0.25 : 0.5;
        var range = OctaveRange;
        var octaves = Math.Abs(range) + 1;
        var length = step * Math.Clamp(Duration, 0, 100) / 100.0;

        for (var i = 0; i * step < beats - 1e-9; i++)
        {
            var round = i / cycle.Count;
            var note = Motif == MotifRandom ? sorted[random.Next(sorted.Count)] : cycle[i % cycle.Count];
            var shift = Math.Sign(range) * (round % octaves) * 12;
            var start = i * step;
            // shuffle: notes on the off-beat of the shuffle resolution move later (50 % = straight)
            var inPair = start % (2 * swing);
            if (Math.Abs(inPair - swing) < 1e-9)
                start += (2 * swing) * (Math.Clamp(ShuffleRate, 0, 100) - 50) / 100.0;
            result.Add(new ArpNote(note + shift, start, Math.Max(length, 0.02 * step)));
        }
        return result;
    }
}

/// <summary>One note of the arpeggio preview: MIDI note, start and length in beats.</summary>
public readonly record struct ArpNote(int Note, double Start, double Length);
