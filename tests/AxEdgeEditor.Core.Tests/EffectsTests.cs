using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class EffectsTests
{
    private static ProgramData Program()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        return session.ReadProgram(1);
    }

    [Fact]
    public void Mfx_parameters_are_4_nibbles_offset_by_32768()
    {
        var p = Program();
        var mfx = p.Mfx[0];

        mfx.SetParameter(2, 1200);
        Assert.Equal(1200, mfx.Parameter(2));
        // 1200 + 32768 = 33968 = 0x84B0 → nibbles 8,4,B,0 at 00 14–00 17
        Assert.Equal([0x08, 0x04, 0x0B, 0x00], mfx.Block.Data.AsSpan(0x14, 4).ToArray());

        mfx.SetParameter(32, -25000); // clamps to -20000
        Assert.Equal(-20000, mfx.Parameter(32));
        Assert.Equal(0x10 + 32 * 4, AxEdgeLayout.Program.Single(b => b.Name == "Program MFX 1").Length);
    }

    [Fact]
    public void Chorus_and_reverb_parameter_offsets_differ()
    {
        var p = Program();
        p.Chorus.SetParameter(1, 5);
        p.Reverb.SetParameter(1, 7);
        Assert.Equal(0x05, p.Chorus.Block.Data[0x07]); // chorus params start at 00 04
        Assert.Equal(0x07, p.Reverb.Block.Data[0x06]); // reverb params start at 00 03
        Assert.Equal(5, p.Chorus.Parameter(1));
        Assert.Equal(7, p.Reverb.Parameter(1));
        Assert.Equal(0x04 + 20 * 4, p.Chorus.Block.Def.Length);
        Assert.Equal(0x03 + 20 * 4, p.Reverb.Block.Def.Length);
    }

    [Fact]
    public void Mfx_control_sens_is_signed()
    {
        var mfx = Program().Mfx[1];
        mfx.SetControlSens(3, -63);
        Assert.Equal(-63, mfx.ControlSens(3));
        Assert.Equal(1, mfx.Block.Data[0x09]);
    }

    [Fact]
    public void Eq_gains_are_signed_and_response_follows_bands()
    {
        var eq = Program().Eq[0];
        eq.Switch = true;
        eq.InputGain = 0;
        eq.LowFrequency = 10;  // 200 Hz
        eq.MidFrequency = 17;  // 1 kHz
        eq.HighFrequency = 23; // 4 kHz
        eq.LowGain = 12;
        eq.MidGain = -12;
        eq.HighGain = 0;

        Assert.Equal(64 + 12, eq.Block.Data[0x01]);
        Assert.InRange(eq.ResponseDb(30), 10, 13);       // well inside the low shelf
        Assert.InRange(eq.ResponseDb(1000), -13, -9);    // mid dip
        Assert.InRange(eq.ResponseDb(15000), -1, 1);     // flat top

        eq.Switch = false;
        Assert.Equal(0, eq.ResponseDb(1000));
    }

    [Fact]
    public void Catalog_falls_back_to_numbers()
    {
        var cat = new EffectCatalog();
        cat.Mfx[1] = new EffectCatalog.TypeInfo { Name = "Equalizer", Parameters = ["Low Freq"] };
        Assert.Equal("Equalizer", cat.MfxName(1));
        Assert.Equal("MFX type 40", cat.MfxName(40));
        Assert.Equal("Low Freq", EffectCatalog.ParameterName(cat.Mfx, 1, 1));
        Assert.Equal("Parameter 2", EffectCatalog.ParameterName(cat.Mfx, 1, 2));
    }

    [Fact]
    public void Repo_effect_catalog_covers_every_type()
    {
        string? path = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && path is null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "docs", "effects.json");
            if (File.Exists(candidate)) path = candidate;
        }
        Assert.NotNull(path);

        var cat = EffectCatalog.Load(path!);
        Assert.Equal(MfxBlock.TypeCount, cat.Mfx.Count);
        Assert.Equal(ChorusBlock.TypeCount, cat.Chorus.Count);
        Assert.Equal(ReverbBlock.TypeCount, cat.Reverb.Count);
        Assert.All(cat.Mfx.Values, t => Assert.InRange(t.Parameters.Count, 0, MfxBlock.ParameterCount));
        Assert.All(cat.Chorus.Values, t => Assert.InRange(t.Parameters.Count, 0, ChorusBlock.ParameterCount));
        Assert.All(cat.Reverb.Values, t => Assert.InRange(t.Parameters.Count, 0, ReverbBlock.ParameterCount));
        Assert.Equal("4TAP PAN DELAY", cat.MfxName(40));
        Assert.Equal("Dly 1 Msec", EffectCatalog.ParameterName(cat.Mfx, 40, 2));
        Assert.Equal("INTEGRA", cat.ReverbName(1));

        // value formats, checked against what the unit stores (Radioactive, MFX 1 = 4TAP PAN DELAY)
        Assert.Equal("ON", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 1)!.Format(1));
        Assert.Equal("1200 msec", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 2)!.Format(1200));
        Assert.Equal("1/2", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 3)!.Format(15));
        Assert.Equal("1/4.", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 6)!.Format(14));
        Assert.Equal("+20 %", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 13)!.Format(59));
        Assert.Equal("0 dB", EffectCatalog.ValueSpecFor(cat.Mfx, 40, 19)!.Format(15));
        Assert.Equal("400 Hz", EffectCatalog.ValueSpecFor(cat.Mfx, 1, 1)!.Format(13));
        Assert.Equal("2.6 sec", EffectCatalog.ValueSpecFor(cat.Reverb, 1, 3)!.Format(26));
    }

    [Theory]
    [InlineData("pan", 64, "C")]
    [InlineData("pan", 0, "L64")]
    [InlineData("pan", 127, "63R")]
    [InlineData("bal", 0, "D100:0W")]
    [InlineData("bal", 30, "D70:30W")]
    public void Special_value_formats(string kind, int raw, string expected) =>
        Assert.Equal(expected, new ValueSpec { Kind = kind }.Format(raw));

    [Fact]
    public void Linear_value_formats()
    {
        var hz = new ValueSpec { Kind = "lin", Step = 0.05, RMin = 1, RMax = 200, Decimals = 2, Unit = "Hz" };
        Assert.Equal("0.05 Hz", hz.Format(1));
        Assert.Equal("10.00 Hz", hz.Format(200));

        var tenths = new ValueSpec { Kind = "lin", Step = 0.1, RMin = -240, RMax = 240, Decimals = 1, Unit = "dB" };
        Assert.Equal("-14.0 dB", tenths.Format(-140));

        var gain = new ValueSpec { Kind = "lin", A = -15, Step = 1, RMin = 0, RMax = 30, Unit = "dB", Signed = true };
        Assert.Equal("+2 dB", gain.Format(17));
        Assert.Equal((0, 30), (gain.RawMin, gain.RawMax));
    }

    [Fact]
    public void Part_follow_tone_mfx_and_output_assign()
    {
        var part = Program().Parts[2];
        part.FollowToneMfx = true;
        part.OutputAssign = 1;
        Assert.True(part.FollowToneMfx);
        Assert.Equal(1, part.ToneBlock.Data[0x19]);
        Assert.Equal(1, part.ToneBlock.Data[0x1D]);
    }
}
