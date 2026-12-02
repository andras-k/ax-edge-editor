using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Tests;

public class ToneVisualTests
{
    private static ToneEditorViewModel Editor()
    {
        var tone = new ToneData(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));
        return new ToneEditorViewModel(5, tone, session: null, EffectCatalog.Empty, new StatusBarViewModel());
    }

    [Fact]
    public void Visual_mode_shows_four_panels_of_the_selected_partial()
    {
        var vm = Editor();
        vm.IsVisual = true;
        Assert.Equal(["PITCH", "FILTER", "FILTER ENV", "AMP"], vm.VisualPanels.Select(p => p.Title));
        Assert.Equal([true, false, true, true], vm.VisualPanels.Select(p => p.HasGraph));
        Assert.All(vm.VisualPanels, p => Assert.Equal(1, p.Partial));

        vm.SelectPartialCommand.Execute(3);
        Assert.All(vm.VisualPanels, p => Assert.Equal(3, p.Partial));
        Assert.True(vm.PartialTabs.Single(t => t.Number == 3).IsSelected);
        Assert.Contains(vm.VisualPanels[0].Values, v => v.Label == "ENV DEPTH");
    }

    [Fact]
    public void Dragging_an_envelope_point_is_an_ordinary_edit()
    {
        var vm = Editor();
        vm.IsVisual = true;
        vm.SelectPartialCommand.Execute(2);
        var amp = vm.VisualPanels.Single(p => p.Title == "AMP");

        amp.Shape!.Move(vm.Tone, amp.Partial, 1, EnvelopeShape.SlotWidth, 1);

        Assert.True(vm.IsDirty);
        Assert.Equal(1023, EnvelopeShape.Amp.Times[0].Get(vm.Tone, 2));
        Assert.Equal(0, EnvelopeShape.Amp.Times[0].Get(vm.Tone, 1));
        vm.RevertCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Equal(0, EnvelopeShape.Amp.Times[0].Get(vm.Tone, 2));
    }

    [Fact]
    public void Panel_values_edit_the_selected_partial()
    {
        var vm = Editor();
        vm.SelectPartialCommand.Execute(4);
        var level = vm.VisualPanels.Single(p => p.Title == "AMP").Values.Single(v => v.Label == "LEVEL");
        level.Raw = 77;
        Assert.Equal(77, ToneParameters.All.Single(p => p.Section == "AMP" && p.Label == "LEVEL").Get(vm.Tone, 4));
    }
}
