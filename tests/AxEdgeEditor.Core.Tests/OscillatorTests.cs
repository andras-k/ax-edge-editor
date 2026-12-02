using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class OscillatorTests
{
    private static ToneParameter P(string label) => ToneParameters.All.Single(p => p.Section == "OSC" && p.Label == label);

    [Fact]
    public void Pulse_width_64_is_half_and_half()
    {
        Assert.Equal(0.5, OscillatorShape.Duty(64), 6);
        var tone = ToneParameterTests.EmptyTone();
        OscillatorShape.Type.Set(tone, OscillatorShape.Va, 1);
        OscillatorShape.VaWave.Set(tone, 1, 1); // SQR
        OscillatorShape.PulseWidth.Set(tone, 32, 1);
        Assert.Equal(1, OscillatorShape.VaAt(tone, 1, 0.2));
        Assert.Equal(-1, OscillatorShape.VaAt(tone, 1, 0.3));
        Assert.Equal(1, OscillatorShape.VaAt(tone, 1, 1.2)); // second cycle
        OscillatorShape.Invert.Set(tone, 1, 1);
        Assert.Equal(-1, OscillatorShape.VaAt(tone, 1, 0.2));
        Assert.Equal("SQR (INV)", OscillatorShape.Name(tone, 1));
    }

    [Fact]
    public void Pulse_width_deforms_other_waveforms_too()
    {
        var tone = ToneParameterTests.EmptyTone();
        OscillatorShape.VaWave.Set(tone, 2, 1); // TRI: peak at a quarter of the cycle with PW 64
        OscillatorShape.PulseWidth.Set(tone, 64, 1);
        Assert.Equal(1, OscillatorShape.VaAt(tone, 1, 0.25), 6);
        OscillatorShape.PulseWidth.Set(tone, 32, 1); // first half squeezed into a quarter
        Assert.Equal(1, OscillatorShape.VaAt(tone, 1, 0.125), 6);
    }

    [Fact]
    public void Pwm_depth_gives_the_range_lfo2_moves_through()
    {
        var tone = ToneParameterTests.EmptyTone();
        OscillatorShape.PulseWidth.Set(tone, 64, 1);
        OscillatorShape.PwmDepth.Set(tone, 64 - 20, 1);
        Assert.Equal((44, 84), OscillatorShape.PwmRange(tone, 1));
        OscillatorShape.PulseWidth.Set(tone, 120, 1);
        Assert.Equal((100, 127), OscillatorShape.PwmRange(tone, 1));
    }

    [Fact]
    public void Super_saw_without_detune_keeps_the_saws_together()
    {
        var tone = ToneParameterTests.EmptyTone();
        OscillatorShape.Detune.Set(tone, 0, 1);
        // same pitch: each saw repeats exactly after one cycle
        for (var v = 0; v < OscillatorShape.SuperSawVoices; v++)
            Assert.Equal(OscillatorShape.SuperSawAt(tone, 1, v, 0.1), OscillatorShape.SuperSawAt(tone, 1, v, 1.1), 6);
        OscillatorShape.Detune.Set(tone, 127, 1);
        Assert.NotEqual(OscillatorShape.SuperSawAt(tone, 1, 0, 0.1), OscillatorShape.SuperSawAt(tone, 1, 0, 1.1), 3);
    }

    [Fact]
    public void Only_drawable_oscillators_have_a_shape()
    {
        var tone = ToneParameterTests.EmptyTone();
        Assert.False(OscillatorShape.HasShape(tone, 1)); // PCM
        foreach (var t in new[] { OscillatorShape.Va, OscillatorShape.SuperSaw, OscillatorShape.Noise })
        {
            OscillatorShape.Type.Set(tone, t, 1);
            Assert.True(OscillatorShape.HasShape(tone, 1));
        }
        OscillatorShape.Type.Set(tone, 2, 1); // PCM-Sync
        Assert.False(OscillatorShape.HasShape(tone, 1));
    }

    [Fact]
    public void Va_settings_and_partial_delay_apply_only_when_they_do_something()
    {
        var tone = ToneParameterTests.EmptyTone();
        Assert.False(ToneRelevance.Applies(P("FAT"), tone, 1));
        Assert.False(ToneRelevance.Applies(P("CLICK TYPE"), tone, 1));
        OscillatorShape.Type.Set(tone, OscillatorShape.Va, 1);
        Assert.True(ToneRelevance.Applies(P("FAT"), tone, 1));
        Assert.True(ToneRelevance.Applies(P("CLICK TYPE"), tone, 1));

        Assert.True(ToneRelevance.Applies(P("DELAY TIME"), tone, 1));
        Assert.False(ToneRelevance.Applies(P("DELAY TIME (NOTE)"), tone, 1));
        P("DELAY TIME SYNC").Set(tone, 1, 1);
        Assert.False(ToneRelevance.Applies(P("DELAY TIME"), tone, 1));
        Assert.True(ToneRelevance.Applies(P("DELAY TIME (NOTE)"), tone, 1));
    }
}
