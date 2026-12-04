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
    public void Visual_mode_shows_the_panels_of_the_selected_partial()
    {
        var vm = Editor();
        vm.IsVisual = true;
        Assert.Equal(["OSC", "PITCH", "LFO 1", "LFO 2", "FILTER", "FILTER ENV", "AMP", "EQ"], vm.VisualPanels.Select(p => p.Title));
        Assert.Equal([false, true, true, true, true, true, true, true], vm.VisualPanels.Select(p => p.HasGraph));
        Assert.All(vm.VisualPanels, p => Assert.Equal(1, p.Partial));

        vm.SelectPartialCommand.Execute(3);
        Assert.All(vm.VisualPanels, p => Assert.Equal(3, p.Partial));
        Assert.True(vm.PartialTabs.Single(t => t.Number == 3).IsSelected);
        Assert.Contains(vm.VisualPanels.Single(p => p.Title == "PITCH").Values, v => v.Label == "ENV DEPTH");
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

    [Fact]
    public void Fields_that_dont_apply_hide_and_come_back()
    {
        var vm = Editor();
        vm.IsVisual = true;
        var osc = vm.VisualPanels.Single(p => p.Title == "OSC");
        var type = osc.Values.Single(v => v.Label == "OSC TYPE");
        var waveL = osc.Values.Single(v => v.Label == "WAVE L");
        var pulse = osc.Values.Single(v => v.Label == "PULSE WIDTH");
        Assert.True(waveL.IsWave);
        Assert.True(waveL.IsApplicable);
        Assert.False(pulse.IsApplicable);

        type.SelectedIndex = 1; // VA
        Assert.False(waveL.IsApplicable);
        Assert.True(pulse.IsApplicable);

        var filter = vm.VisualPanels.Single(p => p.Title == "FILTER");
        Assert.False(filter.Values.Single(v => v.Label == "HPF CUTOFF").IsApplicable);
        filter.Values.Single(v => v.Label == "FILTER TYPE").SelectedIndex = 1; // VCF
        Assert.True(filter.Values.Single(v => v.Label == "HPF CUTOFF").IsApplicable);
        Assert.False(filter.Values.Single(v => v.Label == "TVF FILTER TYPE").IsApplicable);
    }

    [Fact]
    public void Lfo_panel_shows_the_step_editor_only_for_the_step_waveform()
    {
        var vm = Editor();
        vm.SelectPartialCommand.Execute(2);
        var panel = vm.VisualPanels.Single(p => p.Title == "LFO 2");
        Assert.Same(LfoShape.Lfo2, panel.Lfo);
        Assert.Contains(panel.Values, v => v.Label == "WAVEFORM");
        Assert.False(panel.IsStepLfo);
        Assert.False(panel.Values.Single(v => v.Label == "STEP LENGTH").IsApplicable);
        Assert.False(panel.Values.Single(v => v.Label == "RATE NOTE").IsApplicable);

        panel.Values.Single(v => v.Label == "WAVEFORM").Raw = 10; // STEP

        Assert.True(panel.IsStepLfo);
        Assert.True(panel.Values.Single(v => v.Label == "STEP LENGTH").IsApplicable);
        Assert.False(vm.VisualPanels.Single(p => p.Title == "LFO 1").IsStepLfo);

        LfoShape.Lfo2.SetCurve(vm.Tone, 2, 4, 34);
        Assert.True(vm.IsDirty);
        Assert.Equal(34, ToneParameters.All.Single(p => p.Label == "LFO 2 STEP 5 CURVE").Get(vm.Tone, 2));
    }

    [Fact]
    public void Osc_panel_draws_va_and_supersaw_but_not_pcm()
    {
        var vm = Editor();
        vm.IsVisual = true;
        var osc = vm.VisualPanels.Single(p => p.Title == "OSC");
        Assert.False(osc.HasOscShape);
        var changed = new List<string?>();
        osc.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        osc.Values.Single(v => v.Label == "OSC TYPE").Raw = OscillatorShape.SuperSaw;
        vm.FlushPendingRefresh(); // the editor refreshes once per burst of changes

        Assert.True(osc.HasOscShape);
        Assert.Contains(nameof(VisualPanel.HasOscShape), changed);
        Assert.True(osc.Values.Single(v => v.Label == "SUPER SAW DETUNE").IsApplicable);
        Assert.False(osc.Values.Single(v => v.Label == "WAVE L").IsApplicable);
    }

    [Fact]
    public void Structure_tab_shows_all_partials_and_opens_one()
    {
        var vm = Editor();
        vm.IsVisual = true;
        Assert.False(vm.IsStructure);
        vm.ShowStructureCommand.Execute(null);
        Assert.True(vm.IsStructure);
        Assert.False(vm.IsPartialView);
        Assert.DoesNotContain(vm.PartialTabs, t => t.IsSelected);
        Assert.Equal(["STRUCTURE 1-2", "STRUCTURE 3-4", "PHASE LOCK"],
            vm.StructurePanel.Values.Where(v => v.IsApplicable).Select(v => v.Label));

        // a range only highlights its partial, the tab stays
        vm.RangePanel.SelectedPartial = 2;
        Assert.True(vm.IsStructure);
        Assert.Equal(2, vm.StructurePanel.SelectedPartial);

        // a click on a partial in the diagram opens its panels
        var changed = new List<string?>();
        vm.RangePanel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.StructurePanel.SelectedPartial = 3;
        Assert.False(vm.IsStructure);
        Assert.Equal(3, vm.VisualPartial);
        Assert.All(vm.VisualPanels, p => Assert.Equal(3, p.Partial));
        Assert.True(vm.PartialTabs.Single(t => t.Number == 3).IsSelected);
        Assert.Contains(nameof(VisualPanel.SelectedPartial), changed);

        vm.ShowStructureCommand.Execute(null);
        vm.SelectPartialCommand.Execute(3); // the same partial's tab still leaves STRUCTURE
        Assert.False(vm.IsStructure);
    }

    [Fact]
    public void Structure_values_follow_the_pair_mode()
    {
        var vm = Editor();
        vm.IsVisual = true;
        vm.StructurePanel.Values.Single(v => v.Label == "STRUCTURE 1-2").Raw = ToneStructure.Ring;
        vm.FlushPendingRefresh();
        Assert.True(vm.StructurePanel.Values.Single(v => v.Label == "RING 1-2 LEVEL").IsApplicable);
        Assert.False(vm.StructurePanel.Values.Single(v => v.Label == "RING 3-4 LEVEL").IsApplicable);
        Assert.True(vm.IsDirty);
    }

    [Fact]
    public void Routing_panel_sits_in_the_structure_tab_and_redraws_on_changes()
    {
        var vm = Editor();
        vm.IsVisual = true;
        var routing = vm.RoutingPanel;
        Assert.True(routing.HasRouting);
        Assert.True(routing.HasGraph);
        Assert.NotNull(routing.Effects);
        Assert.Equal(["LEVEL", "MFX SW", "MFX TYPE", "CHORUS SEND", "REVERB SEND"], routing.Values.Select(v => v.Label));

        var version = routing.Version;
        ToneRouting.ToggleAssign(vm.Tone, 2);
        vm.FlushPendingRefresh();
        Assert.True(routing.Version > version);

        // the range or routing graph only highlights a partial, the STRUCTURE tab stays
        vm.ShowStructureCommand.Execute(null);
        routing.SelectedPartial = 4;
        Assert.True(vm.IsStructure);
        Assert.Equal(4, vm.VisualPartial);
    }

    [Fact]
    public void Undo_redo_and_partial_copy_in_the_tone_editor()
    {
        var vm = Editor();
        var cutoff = ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF");
        Assert.False(vm.CanUndo);

        cutoff.Set(vm.Tone, 700, 1);
        Assert.True(vm.CanUndo);
        vm.VisualPartial = 1;
        vm.PreparePartialTools();
        Assert.Equal((1, 2), (vm.PartialSource, vm.PartialTarget));
        vm.PartialTarget = 4;
        Thread.Sleep(EditHistory.SameAction + TimeSpan.FromMilliseconds(30)); // a separate action
        vm.CopyPartialCommand.Execute(null);
        Assert.Equal(700, cutoff.Get(vm.Tone, 4));
        Assert.Contains("4", vm.Status);

        vm.UndoCommand.Execute(null);
        Assert.Equal(0, cutoff.Get(vm.Tone, 4));
        Assert.Equal(700, cutoff.Get(vm.Tone, 1));
        Assert.True(vm.CanRedo);
        vm.RedoCommand.Execute(null);
        Assert.Equal(700, cutoff.Get(vm.Tone, 4));

        vm.PartialTarget = 1;
        Assert.False(vm.CanCopyPartial);

        vm.RevertCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanUndo); // revert starts afresh
    }

    [Fact]
    public void Init_partial_and_init_tone_are_undoable_edits()
    {
        var vm = Editor();
        var level = ToneParameters.All.Single(p => p.Section == "AMP" && p.Label == "LEVEL");
        var init = ToneInit.Tone();
        vm.VisualPartial = 2;
        vm.PreparePartialTools();
        Assert.Equal(2, vm.InitPartialNumber);

        vm.InitPartialCommand.Execute(null);
        Assert.Equal(level.Get(init, 1), level.Get(vm.Tone, 2));
        Assert.Equal(0, level.Get(vm.Tone, 1));
        Assert.Contains("2", vm.Status);
        Assert.True(vm.IsDirty);

        vm.UndoCommand.Execute(null);
        Assert.Equal(0, level.Get(vm.Tone, 2));

        Thread.Sleep(EditHistory.SameAction + TimeSpan.FromMilliseconds(30)); // a separate action
        vm.InitToneCommand.Execute(null);
        Assert.True(vm.Tone.SameContent(init));
        Assert.Equal("INIT TONE", vm.Tone.Name.Trim());
        vm.UndoCommand.Execute(null);
        Assert.False(vm.IsDirty);
    }
}
