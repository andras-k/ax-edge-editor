using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class SystemTests
{
    /// <summary>The synthetic image plus a system area with recognisable defaults.</summary>
    internal static VirtualAxEdge Unit()
    {
        var image = ModelTests.SyntheticImage();
        foreach (var def in AxEdgeLayout.System)
        {
            var data = new byte[def.Length];
            if (def.Name == "System Common")
            {
                data[0x00] = 0x00; data[0x01] = 0x04; data[0x02] = 0x00; data[0x03] = 0x00; // master tune 1024 = 0
                data[0x04] = 64; data[0x0E] = 0x07; data[0x0F] = 0x08;                     // key shift 0, tempo 120
            }
            if (def.Name == "System Control") { data[0x04] = 64; }
            if (def.Name is "Master EQ") for (var i = 0; i <= 5; i++) data[i] = 64;
            if (def.Name is "Master Comp") for (var b = 0; b < 3; b++) { data[0x01 + b * 6 + 2] = 64; data[0x01 + b * 6 + 5] = 64; }
            image.Add(new Dt1Message(0x10, AxEdgeMap.System + def.Offset, data));
        }
        return new VirtualAxEdge(image) { Latency = TimeSpan.Zero };
    }

    [Fact]
    public void Reads_the_six_system_blocks_with_typed_values()
    {
        using var session = new AxEdgeSession(Unit(), false);
        var sys = session.ReadSystem();

        Assert.Equal(6, sys.Blocks.Count);
        Assert.Equal(0, sys.Common.MasterTune);
        Assert.Equal(440.0, sys.Common.MasterTuneHz, 3);
        Assert.Equal(120, sys.Common.Tempo);
        Assert.Equal(0, sys.Control.VelocityCurveOffset);
        Assert.Equal(0, sys.MasterEq.Gain(2));
        Assert.Equal(0, sys.MasterComp.Band(1).Threshold);
    }

    [Fact]
    public void Offsets_follow_the_midi_implementation()
    {
        using var session = new AxEdgeSession(Unit(), false);
        var sys = session.ReadSystem();

        sys.Common.MasterTune = 50;                     // +5.0 cent → 1074 = 0x432
        Assert.Equal([0, 4, 3, 2], sys.Common.Block.Data.AsSpan(0, 4).ToArray());
        Assert.Equal(441.27, sys.Common.MasterTuneHz, 2);
        sys.Common.MasterKeyShift = -30;                // clamps to −24
        Assert.Equal(40, sys.Common.Block.Data[0x04]);
        sys.Common.Tempo = 200;
        Assert.Equal([0x0C, 0x08], sys.Common.Block.Data.AsSpan(0x0E, 2).ToArray());
        sys.Common.SetControlSource(4, 96);
        Assert.Equal(96, sys.Common.Block.Data[0x0D]);
        Assert.Equal("AFT", SystemCommon.ControlSourceLabels[96]);
        Assert.Equal("CC33", SystemCommon.ControlSourceLabels[32]);

        sys.Control.SetButtonFunction(7, 115);
        sys.Control.SetButtonMode(7, 1);
        sys.Control.PedalPolarity = 1;
        sys.Control.VelocityCurveOffset = -10;
        Assert.Equal(115, sys.Control.Block.Data[0x0B]);
        Assert.Equal(1, sys.Control.Block.Data[0x12]);
        Assert.Equal(1, sys.Control.Block.Data[0x18]);
        Assert.Equal(54, sys.Control.Block.Data[0x04]);

        sys.MasterEq.SetGain(4, 6); sys.MasterEq.SetFrequency(3, 17); sys.MasterEq.SetMidQ(3, 2); sys.MasterEq.Switch = true;
        Assert.Equal(70, sys.MasterEq.Block.Data[0x05]);
        Assert.Equal(17, sys.MasterEq.Block.Data[0x09]);
        Assert.Equal(2, sys.MasterEq.Block.Data[0x0D]);
        Assert.Equal(1, sys.MasterEq.Block.Data[0x0E]);

        var high = sys.MasterComp.Band(2);
        high.Threshold = -20; high.Ratio = 3; high.GainHalfDb = 7; // +3.5 dB
        sys.MasterComp.SplitHigh = 22;
        Assert.Equal(44, sys.MasterComp.Block.Data[0x0F]);
        Assert.Equal(3, sys.MasterComp.Block.Data[0x10]);
        Assert.Equal(71, sys.MasterComp.Block.Data[0x12]);
        Assert.Equal(2500, MasterComp.SplitFrequencies[sys.MasterComp.Block.Data[0x14]]);
    }

    [Fact]
    public void Master_eq_response_follows_bands()
    {
        using var session = new AxEdgeSession(Unit(), false);
        var eq = session.ReadSystem().MasterEq;
        eq.Switch = true;
        eq.SetFrequency(2, 17); // mid 2 at 1 kHz
        eq.SetMidQ(2, 1);
        eq.SetGain(2, -12);
        Assert.InRange(eq.ResponseDb(1000), -13, -10);
        Assert.InRange(eq.ResponseDb(50), -1, 1);
    }

    [Fact]
    public void Saves_only_changed_blocks_and_verifies()
    {
        var unit = Unit();
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var original = session.ReadSystem();
        var edited = original.Clone();
        edited.Common.Tempo = 90;
        edited.MasterComp.Switch = true;

        var changed = edited.ChangedBlocks(original);
        Assert.Equal(["System Common", "Master Comp"], changed);

        var before = unit.Writes.Count;
        session.SaveSystemVerified(edited, changed);
        Assert.Equal(2, unit.Writes.Count - before);
        Assert.Equal(90, session.ReadSystem().Common.Tempo);
    }
}
