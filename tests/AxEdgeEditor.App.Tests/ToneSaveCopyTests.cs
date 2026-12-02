using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Tests;

/// <summary>Saving a copy of the edited tone into another slot, on the virtual unit only.</summary>
[Collection("WaveLibrary")] // the editor reads the wave names; keep them in a temporary file
public sealed class ToneSaveCopyTests : IDisposable
{
    private readonly string _waves = Path.Combine(Path.GetTempPath(), $"axedge-waves-{Guid.NewGuid():N}.json");

    public ToneSaveCopyTests()
    {
        Log.Enabled = false;
        Environment.SetEnvironmentVariable("AXEDGE_WAVES", _waves);
        WaveLibrary.Reset();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("AXEDGE_WAVES", null);
        WaveLibrary.Reset();
        File.Delete(_waves);
    }

    private static ToneData EmptyTone() => new(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));

    [Fact]
    public async Task A_copy_goes_into_the_chosen_slot_and_the_editor_stays_on_its_tone()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge([]) { Latency = TimeSpan.Zero }, writesEnabled: true);
        var vm = new ToneEditorViewModel(5, EmptyTone(), session, EffectCatalog.Empty, new StatusBarViewModel())
        {
            ToneNameOf = n => $"Slot {n}",
        };
        var saved = new List<int>();
        vm.Saved += (n, _) => saved.Add(n);
        vm.Name = "Bright Pad";
        ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF").Set(vm.Tone, 640, 1);
        Assert.True(vm.IsDirty);

        vm.CopyTarget = 5;
        Assert.False(vm.CanSaveCopy); // its own slot is what Save is for
        vm.PrepareSaveCopy();
        Assert.Equal(6, vm.CopyTargetNumber);
        vm.CopyTarget = 12;
        Assert.Equal("Slot 12", vm.CopyTargetName);
        Assert.Contains("T012", vm.SaveCopyLabel);

        vm.SaveCopyCommand.Execute(null);
        Assert.True(vm.IsConfirmingCopy);
        Assert.Contains("T012 (Slot 12)", vm.SaveCopyConfirm);
        await vm.ConfirmSaveCopyCommand.ExecuteAsync(null);

        Assert.True(session.ReadTone(12).SameContent(vm.Tone));
        Assert.Equal([12], saved);
        Assert.Equal(5, vm.Number);
        Assert.True(vm.IsDirty); // the editor's own slot is still unsaved
        Assert.Contains("T012", vm.Status);
        await WaveLibrary.EnsureAsync(session); // let the editor's wave-name read finish while AXEDGE_WAVES still points here
    }

    [Fact]
    public void No_copy_without_a_unit()
    {
        var vm = new ToneEditorViewModel(5, EmptyTone(), session: null, EffectCatalog.Empty, new StatusBarViewModel()) { CopyTarget = 9 };
        Assert.False(vm.CanSaveCopy);
        vm.SaveCopyCommand.Execute(null);
        Assert.False(vm.IsConfirmingCopy);
    }
}
