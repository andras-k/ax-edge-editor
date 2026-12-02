using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class StructureTests
{
    private static ToneParameter P(string section, string label) => ToneParameters.All.Single(p => p.Section == section && p.Label == label);

    [Fact]
    public void Pairs_make_partial_2_and_4_modulators()
    {
        var tone = ToneParameterTests.EmptyTone();
        Assert.False(ToneStructure.IsModulator(tone, 2));
        ToneStructure.Pair34.Set(tone, ToneStructure.XMod);
        Assert.False(ToneStructure.IsModulator(tone, 2));
        Assert.True(ToneStructure.IsModulator(tone, 4));
        Assert.False(ToneStructure.IsModulator(tone, 3));
        Assert.True(ToneStructure.IsModulatorOnly(tone, 4));
        ToneStructure.Pair34.Set(tone, ToneStructure.Ring);
        Assert.False(ToneStructure.IsModulatorOnly(tone, 4));

        // a modulator sounds when its carrier is switched on
        ToneStructure.Switches[2].Set(tone, 1);
        Assert.True(ToneStructure.Sounds(tone, 4));
        Assert.False(ToneStructure.Sounds(tone, 1));
    }

    [Fact]
    public void A_modulator_uses_its_carriers_ranges()
    {
        var tone = ToneParameterTests.EmptyTone();
        var keyLower = P("KEYBOARD", "KEY RANGE LOWER");
        Assert.True(ToneRelevance.Applies(keyLower, tone, 2));
        ToneStructure.Pair12.Set(tone, ToneStructure.Sync);
        Assert.False(ToneRelevance.Applies(keyLower, tone, 2));
        Assert.True(ToneRelevance.Applies(keyLower, tone, 1));
        Assert.False(ToneRelevance.Applies(P("OSC", "DELAY MODE"), tone, 2));
        Assert.True(ToneRelevance.Applies(P("OSC", "OSC TYPE"), tone, 2));
    }

    [Fact]
    public void Structure_settings_apply_to_their_mode()
    {
        var tone = ToneParameterTests.EmptyTone();
        var ring12 = P("STRUCTURE", "RING 1-2 LEVEL");
        var ringOsc4 = P("STRUCTURE", "RING OSC 4 LEVEL");
        var xmod12 = P("STRUCTURE", "XMOD 1-2 DEPTH");
        var xmod2 = P("STRUCTURE", "XMOD 2 1-2 DEPTH");
        var xmodOsc1 = P("STRUCTURE", "XMOD OSC 1 LEVEL");
        Assert.False(ToneRelevance.Applies(ring12, tone, 1));
        Assert.True(ToneRelevance.Applies(P("STRUCTURE", "STRUCTURE 1-2"), tone, 1));

        ToneStructure.Pair12.Set(tone, ToneStructure.Ring);
        Assert.True(ToneRelevance.Applies(ring12, tone, 1));
        Assert.False(ToneRelevance.Applies(ringOsc4, tone, 1));

        ToneStructure.Pair12.Set(tone, ToneStructure.XMod2);
        Assert.True(ToneRelevance.Applies(xmod2, tone, 1));
        Assert.False(ToneRelevance.Applies(xmod12, tone, 1));
        Assert.True(ToneRelevance.Applies(xmodOsc1, tone, 1));
    }

    [Fact]
    public void Ranges_fade_beyond_their_edges()
    {
        var tone = ToneParameterTests.EmptyTone();
        var key = PartialRange.Key;
        key.Lower.Set(tone, 60, 1);
        key.Upper.Set(tone, 72, 1);
        key.FadeLower.Set(tone, 10, 1);
        Assert.Equal(1, key.Level(tone, 1, 66));
        Assert.Equal(0.5, key.Level(tone, 1, 55), 6);
        Assert.Equal(0, key.Level(tone, 1, 40));
        Assert.Equal(0, key.Level(tone, 1, 73)); // no upper fade: cut off
    }

    [Fact]
    public void Moving_an_edge_keeps_the_range_in_order()
    {
        var tone = ToneParameterTests.EmptyTone();
        var vel = PartialRange.Velocity;
        vel.Lower.Set(tone, 20, 2);
        vel.Upper.Set(tone, 100, 2);
        vel.Move(tone, 2, PartialRange.Handle.Lower, 120);
        Assert.Equal(100, vel.Lower.Get(tone, 2));
        vel.Move(tone, 2, PartialRange.Handle.Upper, 0);
        Assert.Equal(100, vel.Upper.Get(tone, 2));
        vel.Move(tone, 2, PartialRange.Handle.FadeLower, 70);
        Assert.Equal(30, vel.FadeLower.Get(tone, 2));
        vel.Move(tone, 2, PartialRange.Handle.FadeUpper, 90);
        Assert.Equal(0, vel.FadeUpper.Get(tone, 2));
        Assert.Equal(1, vel.Min);
    }

    [Fact]
    public void Routing_toggles_dry_and_mfx_and_hides_the_partials_sends()
    {
        var tone = ToneParameterTests.EmptyTone();
        Assert.Equal("REVERB SEND", ToneRouting.ReverbSend.Label);
        Assert.False(ToneRouting.ToMfx(tone, 3));
        Assert.True(ToneRelevance.Applies(ToneRouting.ReverbSend, tone, 3));
        Assert.True(ToneRelevance.Applies(ToneRouting.ChorusSend, tone, 3));

        ToneRouting.ToggleAssign(tone, 3);
        Assert.True(ToneRouting.ToMfx(tone, 3));
        Assert.False(ToneRouting.ToMfx(tone, 1));
        // through the MFX only the MFX's own sends count
        Assert.False(ToneRelevance.Applies(ToneRouting.ReverbSend, tone, 3));
        Assert.False(ToneRelevance.Applies(ToneRouting.ChorusSend, tone, 3));
        Assert.True(ToneRelevance.Applies(ToneRouting.ReverbSend, tone, 1));
        Assert.True(ToneRelevance.Applies(ToneRouting.Level, tone, 3));

        ToneRouting.ToggleAssign(tone, 3);
        Assert.False(ToneRouting.ToMfx(tone, 3));
    }
}
