using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Tests;

/// <summary>Safety copies in a temporary folder, restored to the virtual unit only.</summary>
[Collection("SlotBackups")] // the folder is global
public sealed class BackupsToneRestoreTests : IDisposable
{
    private readonly string _previous = SlotBackups.Folder;

    public BackupsToneRestoreTests() => SlotBackups.Folder = Directory.CreateTempSubdirectory("axedge-slots-").FullName;

    public void Dispose()
    {
        Directory.Delete(SlotBackups.Folder, recursive: true);
        SlotBackups.Folder = _previous;
    }

    /// <summary>The safety copies, whatever full backups this computer has (the screen opens on the newest source).</summary>
    private static BackupsViewModel OnSafetyCopies(BackupsViewModel vm)
    {
        vm.SelectedSource = vm.Sources.Single(s => s.IsSafety);
        return vm;
    }

    private static ToneData Tone(string name, int cutoff)
    {
        var tone = new ToneData(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));
        tone.Block("Tone Common").SetAscii(0, AxEdgeMap.NameLength, name);
        ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF").Set(tone, cutoff, 2);
        return tone;
    }

    [Fact]
    public void Safety_copies_of_tones_are_listed_on_their_own_tab()
    {
        SlotBackups.SaveTone(12, Tone("Glass Pad", 700));
        SlotBackups.Save(3, ProgramData.Partial([]));
        var vm = OnSafetyCopies(new BackupsViewModel(() => null, _ => null, (_, _) => { }, _ => { }));

        Assert.True(vm.SelectedSource?.IsSafety);
        Assert.Equal(2, vm.SelectedSource!.SafetyCount);
        Assert.Contains("1", vm.ProgramsTab);
        Assert.Contains("1", vm.TonesTab);
        Assert.Equal(["P003"], vm.Entries.Select(e => e.NumberLabel));
        Assert.Equal(320, vm.TargetMax);

        vm.ShowTonesCommand.Execute(null);
        var tone = Assert.Single(vm.Entries);
        Assert.Equal("T012", tone.NumberLabel);
        Assert.Equal("Glass Pad", tone.Name.Trim());
        Assert.Equal(256, vm.TargetMax);
        vm.SelectedEntry = tone;
        Assert.Equal(12, vm.TargetSlot);
        Assert.Contains("T012", vm.RestoreLabel);

        // no unit: nothing is written
        vm.RestoreCommand.Execute(null);
        Assert.False(vm.IsConfirming);
    }

    [Fact]
    public void Only_tone_copies_open_on_the_tones_tab()
    {
        SlotBackups.SaveTone(7, Tone("Keys", 500));
        var vm = OnSafetyCopies(new BackupsViewModel(() => null, _ => null, (_, _) => { }, _ => { }));
        Assert.True(vm.ShowingTones);
        Assert.Equal(["T007"], vm.Entries.Select(e => e.NumberLabel));
    }

    [Fact]
    public async Task A_tone_copy_is_restored_into_any_user_tone_slot()
    {
        var saved = Tone("Warm Bass", 333);
        SlotBackups.SaveTone(5, saved);
        using var session = new AxEdgeSession(new VirtualAxEdge([]) { Latency = TimeSpan.Zero }, writesEnabled: true);
        var written = new List<(int, string)>();
        var vm = OnSafetyCopies(new BackupsViewModel(() => session, _ => null, (_, _) => { }, _ => { },
            currentToneName: n => $"Old {n}", toneWritten: (n, t) => written.Add((n, t.Name.Trim()))));

        vm.ShowTonesCommand.Execute(null);
        vm.SelectedEntry = vm.Entries.Single();
        vm.TargetSlot = 9;
        vm.RestoreCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        Assert.Contains("T009 (Old 9)", vm.ConfirmText);

        await vm.ConfirmRestoreCommand.ExecuteAsync(null);

        Assert.Equal([(9, "Warm Bass")], written);
        Assert.True(session.ReadTone(9).SameContent(saved));
        Assert.Contains("T009", vm.Status);
    }
}
