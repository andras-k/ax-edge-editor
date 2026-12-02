using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class EnvelopeTests
{
    private static ToneParameter P(string section, string label) =>
        ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    [Fact]
    public void Points_follow_the_times_in_fixed_slots()
    {
        var tone = ToneParameterTests.EmptyTone();
        P("FILTER ENV", "T1/ATTACK").Set(tone, 1023, 2);
        P("FILTER ENV", "T3/DECAY").Set(tone, 0, 2);
        P("FILTER ENV", "L1").Set(tone, 1023, 2);
        P("FILTER ENV", "L3/SUSTAIN").Set(tone, 512, 2);

        var points = EnvelopeShape.Filter.Points(tone, 2);

        Assert.Equal(6, points.Count);
        Assert.Equal(EnvelopeShape.SlotWidth, points[1].X, 6);       // T1 at full length: end of its slot
        Assert.Equal(1, points[1].Y, 6);
        Assert.Equal(2 * EnvelopeShape.SlotWidth, points[3].X, 6);   // T3 = 0: start of its slot
        Assert.Equal(512 / 1023.0, points[3].Y, 6);
        Assert.Equal(points[3].Y, points[4].Y);                      // sustain is flat
        Assert.Null(points[4].Time);
        Assert.Null(points[4].Level);
        Assert.True(points[5].X <= 1);
    }

    [Fact]
    public void Dragging_a_point_sets_its_time_and_level_only()
    {
        var tone = ToneParameterTests.EmptyTone();
        var shape = EnvelopeShape.Filter;

        Assert.True(shape.Move(tone, 1, 2, EnvelopeShape.SlotWidth * 1.5, 0.25));

        Assert.InRange(P("FILTER ENV", "T2").Get(tone, 1), 511, 512);
        Assert.InRange(P("FILTER ENV", "L2").Get(tone, 1), 255, 256);
        Assert.Equal(0, P("FILTER ENV", "T2").Get(tone, 2));
        Assert.Equal(0, P("FILTER ENV", "T1/ATTACK").Get(tone, 1));
        Assert.False(shape.Move(tone, 1, 4, 0.5, 0.5));              // end of sustain is not a handle
    }

    [Fact]
    public void Dragging_beyond_the_slot_stops_at_its_ends()
    {
        var tone = ToneParameterTests.EmptyTone();
        EnvelopeShape.Filter.Move(tone, 1, 1, 0.9, 2);
        Assert.Equal(1023, P("FILTER ENV", "T1/ATTACK").Get(tone, 1));
        Assert.Equal(1023, P("FILTER ENV", "L1").Get(tone, 1));
        EnvelopeShape.Filter.Move(tone, 1, 1, -1, -1);
        Assert.Equal(0, P("FILTER ENV", "T1/ATTACK").Get(tone, 1));
        Assert.Equal(0, P("FILTER ENV", "L1").Get(tone, 1));
    }

    [Fact]
    public void Amp_starts_and_ends_at_zero()
    {
        var tone = ToneParameterTests.EmptyTone();
        var points = EnvelopeShape.Amp.Points(tone, 1);
        Assert.Equal(0, points[0].Y);
        Assert.Null(points[0].Level);
        Assert.Equal(0, points[5].Y);
        Assert.Null(points[5].Level);
        Assert.NotNull(points[5].Time);
    }

    [Fact]
    public void Pitch_levels_are_drawn_around_the_middle()
    {
        var tone = ToneParameterTests.EmptyTone();
        var l1 = P("PITCH ENV", "L1");
        l1.Set(tone, 1024, 1);
        Assert.True(EnvelopeShape.Pitch.Bipolar);
        Assert.Equal(0.5, EnvelopeShape.Pitch.Points(tone, 1)[1].Y, 6);
        EnvelopeShape.Pitch.Move(tone, 1, 1, 0, 1);
        Assert.Equal(1535, l1.Get(tone, 1));
        Assert.Equal("+511", l1.Format(1535));
    }
}
