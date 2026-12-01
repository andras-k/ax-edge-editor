using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class ProgramChangesTests
{
    public ProgramChangesTests() => Log.Enabled = false;

    private static ProgramData Program()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, writesEnabled: false);
        return session.ReadProgram(1);
    }

    private static readonly ParameterField[] Fields =
    [
        new("Program Common", 0x00, 16, "Program", (_, _) => "Name", b => $"“{b.GetAscii(0x00, 16).Trim()}”"),
        ParameterField.Value("Program Common", 0x11, "Program", "Tempo", v => $"{v} BPM", length: 2),
        ParameterField.Value("Program Tone 1", 0x03, "Part 1", "Level", v => v.ToString()),
        ParameterField.Value("Program Tone 1", 0x04, "Part 1", "Pan", v => v == 64 ? "C" : v < 64 ? $"L{64 - v}" : $"{v - 64}R"),
        // the vocoder envelope reads 3 and above as LONG – a byte that changes without changing the reading
        ParameterField.Value("Program Vocoder", 0x03, "Vocoder", "Envelope", v => Math.Min(v, 2) == 2 ? "LONG" : "SHORT"),
        new("Program MFX 1", 0x10, 4, "Part 1 MFX", (_, after) => after.Get(0x00) == 0 ? null : "Parameter 1", b => b.GetNibbles(0x10, 4).ToString()),
    ];

    private static List<ParameterChange> Compare(ProgramData saved, ProgramData edited) =>
        ProgramChanges.Compare(saved, edited, Fields, n => $"{n} other");

    [Fact]
    public void Same_program_has_no_changes()
    {
        var saved = Program();
        Assert.Empty(Compare(saved, saved.Clone()));
    }

    [Fact]
    public void Each_changed_parameter_is_one_line_with_both_values_read()
    {
        var saved = Program();
        var edited = saved.Clone();
        edited.Name = "Lead";
        edited.Common.Tempo = 96;
        edited.Parts[0].Level = saved.Parts[0].Level == 50 ? 51 : 50;
        edited.Parts[0].Pan = -10;

        var changes = Compare(saved, edited);

        Assert.Equal(["Name", "Tempo", "Level", "Pan"], changes.Select(c => c.Label));
        Assert.Equal(new ParameterChange("Program", "Name", "“Prog 1”", "“Lead”"), changes[0]);
        Assert.Equal(("120 BPM", "96 BPM"), (changes[1].From, changes[1].To));
        Assert.Equal("L10", changes[3].To);
        Assert.All(changes, c => Assert.NotEqual(c.From, c.To));
    }

    [Fact]
    public void Bytes_no_field_explains_are_counted_per_block_in_its_section()
    {
        var saved = Program();
        var edited = saved.Clone();
        var tone = edited.Block("Program Tone 1");
        tone.Set(0x30, tone.Get(0x30) ^ 1);
        tone.Set(0x31, tone.Get(0x31) ^ 1);
        var zone = edited.Block("Program Zone 2");
        zone.Set(0x20, zone.Get(0x20) ^ 1);

        var changes = Compare(saved, edited);

        Assert.Equal(2, changes.Count);
        Assert.Equal(new ParameterChange("Part 1", "2 other", null, null), changes[0]);
        Assert.Equal(new ParameterChange("Program Zone 2", "1 other", null, null), changes[1]); // no field: the block name
    }

    [Fact]
    public void A_byte_change_that_reads_the_same_is_still_listed_as_other()
    {
        var saved = Program();
        saved.Block("Program Vocoder").Set(0x03, 2);
        var edited = saved.Clone();
        edited.Block("Program Vocoder").Set(0x03, 3);

        Assert.Equal([new ParameterChange("Vocoder", "1 other", null, null)], Compare(saved, edited));
    }

    [Fact]
    public void A_field_without_a_label_explains_its_bytes_without_a_line()
    {
        var saved = Program();
        var edited = saved.Clone();
        edited.Mfx[0].SetParameter(1, 5); // type 0 in the synthetic program: label null

        Assert.Empty(Compare(saved, edited));

        edited.Mfx[0].Type = 3;
        var changes = Compare(saved, edited);
        Assert.Equal(["Parameter 1", "1 other"], changes.Select(c => c.Label)); // the type byte has no field here
    }
}
