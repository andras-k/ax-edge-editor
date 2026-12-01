using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class CopyTests
{
    private static (ProgramData Source, ProgramData Target) Programs()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        return (session.ReadProgram(2), session.ReadProgram(3));
    }

    [Fact]
    public void Copies_chosen_sections_of_a_part_into_another_part()
    {
        var (src, dst) = Programs();
        src.Parts[1].Level = 33;
        src.Parts[1].SetKeyRange(40, 50);
        src.Eq[1].LowGain = 7;
        src.Mfx[1].Type = 5;
        var changes = new List<ByteChange>();
        dst.Changed += changes.Add;

        ProgramCopy.CopyPart(src, 2, dst, 4, PartSections.ToneAndMix | PartSections.Eq);

        Assert.Equal(33, dst.Parts[3].Level);
        Assert.Equal(src.Parts[1].Tone, dst.Parts[3].Tone);
        Assert.Equal(7, dst.Eq[3].LowGain);
        Assert.NotEqual(40, dst.Parts[3].KeyLow);  // zones not chosen
        Assert.NotEqual(5, dst.Mfx[3].Type);       // MFX not chosen
        Assert.Equal(["Program Tone 4", "Program EQ 4"], changes.Select(c => c.Block));
    }

    [Fact]
    public void Copies_program_wide_sections_and_only_the_controller_bytes_of_common()
    {
        var (src, dst) = Programs();
        src.Arpeggio.Motif = 3;
        src.Vocoder.Level = 99;
        src.Carrier.Level = 44;
        src.Common.KnobFunction = 74;
        src.Common.Tempo = 150;

        ProgramCopy.CopyProgram(src, dst, ProgramSections.Arpeggio | ProgramSections.Vocoder | ProgramSections.Controllers);

        Assert.Equal(3, dst.Arpeggio.Motif);
        Assert.Equal(99, dst.Vocoder.Level);
        Assert.Equal(44, dst.Carrier.Level);
        Assert.Equal(74, dst.Common.KnobFunction);
        Assert.Equal(120, dst.Common.Tempo);          // tempo and name stay
        Assert.Equal("Prog 3", dst.Name);
    }

    [Fact]
    public void Copying_identical_data_changes_nothing()
    {
        var (src, dst) = Programs();
        var changes = 0;
        dst.Changed += _ => changes++;
        ProgramCopy.CopyProgram(dst.Clone(), dst, ProgramSections.Ifx | ProgramSections.Reverb);
        Assert.Equal(0, changes);
    }
}
