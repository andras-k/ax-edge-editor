using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class LfoTests
{
    [Fact]
    public void Step_curves_sit_after_the_step_values()
    {
        // MIDI Implementation, Partial LFO: Step Curve 1-16 at 00 3F-00 4E (LFO 1) and 01 0E-01 1D (LFO 2)
        Assert.Equal(Enumerable.Range(63, 16), LfoShape.Lfo1.Curves.Select(p => p.Offset));
        Assert.Equal(Enumerable.Range(142, 16), LfoShape.Lfo2.Curves.Select(p => p.Offset));
        Assert.All(LfoShape.Lfo1.Curves, p => Assert.Equal((0, 36), (p.Min, p.Max)));
    }

    [Fact]
    public void Steps_are_values_times_their_curve()
    {
        var tone = ToneParameterTests.EmptyTone();
        var lfo = LfoShape.Lfo1;
        lfo.Waveform.Set(tone, 10, 1);
        lfo.SetStepCount(tone, 1, 2);
        lfo.SetStepValue(tone, 1, 0, 72);
        lfo.SetStepValue(tone, 1, 1, -36);
        lfo.SetCurve(tone, 1, 1, 7); // rising saw

        Assert.Equal(2, lfo.StepCount(tone, 1));
        Assert.Equal(1, lfo.StepAt(tone, 1, 0.25), 6);
        Assert.Equal(-0.5 * 0.5, lfo.StepAt(tone, 1, 0.75), 6);
        Assert.Equal(72 + 128, lfo.Steps[0].Get(tone, 1));
        Assert.Equal("+72", lfo.Steps[0].Format(lfo.Steps[0].Get(tone, 1)));
        lfo.SetStepValue(tone, 1, 0, 500);
        Assert.Equal(72, lfo.StepValue(tone, 1, 0));
    }

    [Theory]
    [InlineData(1, 0.3, 1)]
    [InlineData(2, 0.25, 1)]
    [InlineData(2, 0.75, 0)]
    [InlineData(8, 0.75, 0.5)]   // rising saw ×2
    [InlineData(11, 0.25, 0.75)] // falling saw
    [InlineData(34, 0.5, 1)]     // triangle
    [InlineData(32, 0.5, 0.5)]   // S-curve
    public void Curve_shapes(int curve, double t, double expected) =>
        Assert.Equal(expected, LfoShape.CurveShape(curve, t), 6);

    [Fact]
    public void Every_curve_stays_between_0_and_1()
    {
        for (var c = 0; c < LfoShape.CurveCount; c++)
            for (var t = 0.0; t <= 1; t += 0.01)
                Assert.InRange(LfoShape.CurveShape(c, t), 0, 1);
    }

    [Fact]
    public void Delay_and_fade_shape_the_amount()
    {
        var tone = ToneParameterTests.EmptyTone();
        var lfo = LfoShape.Lfo1;
        lfo.Delay.Set(tone, 1023, 1);
        lfo.FadeTime.Set(tone, 1023, 1);
        lfo.FadeMode.Set(tone, 0, 1); // ON-IN
        Assert.Equal(0, lfo.Amount(tone, 1, LfoShape.SlotWidth * 0.9));
        Assert.Equal(0.5, lfo.Amount(tone, 1, LfoShape.SlotWidth * 1.5), 6);
        Assert.Equal(1, lfo.Amount(tone, 1, 0.9));

        lfo.FadeMode.Set(tone, 1, 1); // ON-OUT
        Assert.Equal(1, lfo.Amount(tone, 1, 0.1));
        Assert.Equal(0, lfo.Amount(tone, 1, 0.9));

        lfo.FadeMode.Set(tone, 3, 1); // OFF-OUT: full while the key is held
        Assert.Equal(1, lfo.Amount(tone, 1, LfoShape.NoteOff - 0.01));
        Assert.Equal(0, lfo.Amount(tone, 1, 0.99));

        lfo.DragDelay(tone, 1, LfoShape.NoteOff + LfoShape.SlotWidth / 2);
        Assert.InRange(lfo.Delay.Get(tone, 1), 511, 512);
    }

    [Fact]
    public void Offset_moves_the_wave()
    {
        var tone = ToneParameterTests.EmptyTone();
        var lfo = LfoShape.Lfo2;
        lfo.Offset.Set(tone, 128 + 100, 1); // +100: only the upper half
        lfo.Waveform.Set(tone, 4, 1);       // SQR
        Assert.Equal(1, lfo.ValueAt(tone, 1, 0.01), 6);
        Assert.Equal(0, lfo.ValueAt(tone, 1, 1 / lfo.Cycles(tone, 1) * 0.75), 6);
    }

    [Theory]
    [InlineData("1/4", 1)]
    [InlineData("1/16T", 1 / 6.0)]
    [InlineData("1/8.", 0.75)]
    [InlineData("2", 8)]
    public void Note_lengths_in_beats(string note, double beats) => Assert.Equal(beats, LfoShape.NoteBeats(note), 6);

    [Fact]
    public void Tempo_sync_counts_cycles_from_the_note()
    {
        var tone = ToneParameterTests.EmptyTone();
        var lfo = LfoShape.Lfo1;
        lfo.TempoSync.Set(tone, 1, 1);
        lfo.RateNote.Set(tone, lfo.RateNote.Items!.IndexOf("1/16"), 1);
        Assert.Equal(8, lfo.Cycles(tone, 1), 6);
        Assert.True(ToneRelevance.Applies(lfo.RateNote, tone, 1));
        Assert.False(ToneRelevance.Applies(lfo.Rate, tone, 1));
        Assert.False(ToneRelevance.Applies(lfo.Steps[0], tone, 1));
        lfo.Waveform.Set(tone, 10, 1);
        Assert.True(ToneRelevance.Applies(lfo.Steps[0], tone, 1));
        Assert.False(ToneRelevance.Applies(lfo.Steps[0], tone, 2));
    }
}
