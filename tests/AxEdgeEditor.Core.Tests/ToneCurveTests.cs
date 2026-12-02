using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class ToneCurveTests
{
    private static ToneParameter P(string section, string label) =>
        ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    private static (ToneData Tone, FilterResponse Filter) Tvf(int type, int cutoff = 512, int resonance = 0)
    {
        var tone = ToneParameterTests.EmptyTone();
        FilterResponse.TvfType.Set(tone, type, 1);
        FilterResponse.Cutoff.Set(tone, cutoff, 1);
        FilterResponse.Resonance.Set(tone, resonance, 1);
        return (tone, new FilterResponse(tone, 1));
    }

    [Fact]
    public void Cutoff_maps_onto_20_Hz_to_20_kHz_and_back()
    {
        Assert.Equal(20, FilterResponse.CutoffHz(0), 3);
        Assert.Equal(20000, FilterResponse.CutoffHz(1023), 3);
        Assert.Equal(700, FilterResponse.CutoffRaw(FilterResponse.CutoffHz(700)));
    }

    [Fact]
    public void Low_pass_passes_lows_and_cuts_highs()
    {
        var (_, lpf) = Tvf(1);
        var fc = lpf.CutoffHzValue;
        Assert.InRange(lpf.ResponseDb(fc / 20), -0.5, 0.5);
        Assert.True(lpf.ResponseDb(fc * 10) < -30);
        Assert.Equal("LPF", lpf.TypeName);
    }

    [Fact]
    public void Resonance_makes_a_peak_at_the_cutoff()
    {
        var (_, flat) = Tvf(1, resonance: 0);
        var (_, res) = Tvf(1, resonance: 900);
        Assert.True(res.ResponseDb(res.CutoffHzValue) > 15);
        Assert.True(flat.ResponseDb(flat.CutoffHzValue) < 0);
    }

    [Fact]
    public void High_pass_band_pass_peaking_and_off()
    {
        var (_, hpf) = Tvf(3);
        Assert.True(hpf.ResponseDb(hpf.CutoffHzValue / 10) < -30);
        Assert.InRange(hpf.ResponseDb(hpf.CutoffHzValue * 20), -0.5, 0.5);

        var (_, bpf) = Tvf(2);
        Assert.InRange(bpf.ResponseDb(bpf.CutoffHzValue), -0.5, 0.5);
        Assert.True(bpf.ResponseDb(bpf.CutoffHzValue * 10) < -15);

        var (_, pkg) = Tvf(4, resonance: 1023);
        Assert.InRange(pkg.ResponseDb(pkg.CutoffHzValue), 17, 19);

        var (_, off) = Tvf(0);
        Assert.False(off.Switch);
        Assert.Equal(0, off.ResponseDb(1000));
    }

    [Fact]
    public void Vcf_slope_and_hpf()
    {
        var tone = ToneParameterTests.EmptyTone();
        FilterResponse.Kind.Set(tone, 1, 1);
        FilterResponse.Cutoff.Set(tone, 700, 1);
        var vcf = new FilterResponse(tone, 1);
        FilterResponse.Slope.Set(tone, 0, 1);
        var at12 = vcf.ResponseDb(vcf.CutoffHzValue * 8);
        FilterResponse.Slope.Set(tone, 2, 1);
        var at24 = vcf.ResponseDb(vcf.CutoffHzValue * 8);
        Assert.True(at24 < at12 - 20);

        Assert.InRange(vcf.ResponseDb(30), -1, 0.5);
        FilterResponse.HpfCutoff.Set(tone, 300, 1);
        Assert.True(vcf.ResponseDb(30) < -10);
        Assert.StartsWith("VCF", vcf.TypeName);
    }

    [Fact]
    public void Partial_eq_follows_its_gains()
    {
        var tone = ToneParameterTests.EmptyTone();
        PartialEqResponse.Sw.Set(tone, 1, 2);
        foreach (var g in new[] { PartialEqResponse.LowGain, PartialEqResponse.MidGain, PartialEqResponse.HighGain }) g.Set(tone, 1024, 2);
        PartialEqResponse.LowFreq.Set(tone, 200, 2);
        PartialEqResponse.MidFreq.Set(tone, 1000, 2);
        PartialEqResponse.HighFreq.Set(tone, 8000, 2);
        PartialEqResponse.MidQ.Set(tone, 10, 2);
        PartialEqResponse.MidGain.Set(tone, 1024 + 120, 2); // +12 dB
        var eq = new PartialEqResponse(tone, 2);
        Assert.True(eq.Switch);
        Assert.InRange(eq.ResponseDb(1000), 11, 13);
        Assert.InRange(eq.ResponseDb(50), -1, 1);
    }

    [Fact]
    public void Only_the_fields_of_the_chosen_oscillator_and_filter_apply()
    {
        var tone = ToneParameterTests.EmptyTone();
        var oscType = P("OSC", "OSC TYPE");
        Assert.True(ToneRelevance.Applies(P("OSC", "WAVE L"), tone, 1));      // PCM
        Assert.False(ToneRelevance.Applies(P("OSC", "PULSE WIDTH"), tone, 1));
        oscType.Set(tone, 1, 1);                                              // VA
        Assert.False(ToneRelevance.Applies(P("OSC", "WAVE L"), tone, 1));
        Assert.True(ToneRelevance.Applies(P("OSC", "PULSE WIDTH"), tone, 1));
        Assert.True(ToneRelevance.Applies(P("OSC", "WAVE L"), tone, 2));      // other partial still PCM
        Assert.True(ToneRelevance.Applies(P("OSC", "FAT"), tone, 1));

        Assert.False(ToneRelevance.Applies(FilterResponse.VcfType, tone, 1)); // TVF
        Assert.False(ToneRelevance.Applies(FilterResponse.Cutoff, tone, 1));  // TVF OFF
        FilterResponse.TvfType.Set(tone, 1, 1);
        Assert.True(ToneRelevance.Applies(FilterResponse.Cutoff, tone, 1));
        FilterResponse.Kind.Set(tone, 1, 1);
        Assert.True(ToneRelevance.Applies(FilterResponse.HpfCutoff, tone, 1));
        Assert.False(ToneRelevance.Applies(FilterResponse.TvfType, tone, 1));
    }
}
