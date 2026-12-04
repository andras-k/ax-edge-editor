using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Tests;

/// <summary>The vocoder carrier's MFX (Program MFX 5) on the Effects tab and in the list of unsaved changes.</summary>
public class CarrierMfxEditorTests
{
    [Fact]
    public void The_effects_tab_has_a_row_for_the_carrier()
    {
        var program = ProgramData.Partial([]);
        program.CarrierMfx.Type = 5;
        var library = new Library { Programs = [], Tones = [] };
        var editor = new ProgramEditorViewModel(1, program, library, session: null);
        var effects = editor.Effects;

        Assert.Equal(4, effects.Rows.Count);
        Assert.NotNull(effects.CarrierRow);
        Assert.Same(editor.Carrier, effects.CarrierRow!.Part);
        Assert.Same(effects.CarrierMfx, effects.CarrierRow.Mfx);
        Assert.Contains(effects.CarrierMfx, effects.All);

        // the row's switches edit part 5
        effects.CarrierRow.FollowToneMfx = true;
        Assert.True(program.Carrier.FollowToneMfx);
        effects.CarrierRow.ToIfx = true;
        Assert.Equal(1, program.Carrier.OutputAssign);
        Assert.False(program.Parts[0].FollowToneMfx);
    }

    [Fact]
    public void A_change_of_the_carrier_mfx_is_listed()
    {
        var fields = ProgramFields.Build(new Library { Programs = [], Tones = [] }, EffectCatalog.Empty);
        Assert.Contains(fields, f => f.Block == AxEdgeLayout.CarrierMfx && f.Offset == 0x00);
        Assert.Contains(fields, f => f.Block == AxEdgeLayout.CarrierMfx && f.Offset == 0x10);
    }
}
