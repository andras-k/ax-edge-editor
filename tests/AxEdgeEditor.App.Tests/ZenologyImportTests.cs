using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;
using static AxEdgeEditor.Core.Tests.ZenologyFiles;

namespace AxEdgeEditor.App.Tests;

public sealed class ZenologyImportTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("axedge-zen-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static ToneEditorViewModel Editor()
    {
        var tone = new ToneData(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));
        return new ToneEditorViewModel(5, tone, session: null, EffectCatalog.Empty, new StatusBarViewModel());
    }

    private string File(string name, byte[] bytes)
    {
        var path = Path.Combine(_dir, name);
        System.IO.File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public async Task A_single_tone_export_replaces_the_edited_tone_until_revert()
    {
        var vm = Editor();
        var before = vm.Tone.Clone();
        var record = Named(RandomRecord(new Random(7)), "Glass Pad");
        var asked = false;
        vm.ShowZenologyPicker = _ => { asked = true; return Task.FromResult<ZenologyToneRow?>(null); };

        await vm.ImportZenologyAsync(File("pad.svz", Svz(record)));

        Assert.False(asked); // one tone: no list to choose from
        Assert.Equal("Glass Pad", vm.Name);
        Assert.True(vm.Tone.SameContent(ZenologyToneCodec.Decode(record)));
        Assert.True(vm.IsDirty); // nothing is written to the unit before Save
        Assert.Contains("T005", vm.Status);

        vm.RevertCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.True(vm.Tone.SameContent(before));
    }

    [Fact]
    public async Task A_bank_shows_its_tones_and_loads_the_chosen_one()
    {
        var vm = Editor();
        var rng = new Random(3);
        var broken = Named(RandomRecord(rng), "Broken");
        broken[ZenologyToneCodec.Fields.First(f => f.Block == "Tone Common" && f.Name == "Category").RecordOffset] = 200;
        var bank = Bank(Named(RandomRecord(rng), "Bass One"), broken, Named(RandomRecord(rng), "Keys Two"));
        ZenologyPickerViewModel? shown = null;
        vm.ShowZenologyPicker = picker =>
        {
            shown = picker;
            Assert.Equal(["Bass One", "Broken", "Keys Two"], picker.Tones.Select(t => t.Name));
            Assert.Equal("Bass One", picker.SelectedTone?.Name);

            picker.SelectedTone = picker.Tones[1];
            Assert.False(picker.CanAccept); // a record with a value out of range never reaches the unit
            Assert.Null(picker.Result);
            Assert.Contains("Category", picker.Status);

            picker.Search = "keys";
            Assert.Equal(["Keys Two"], picker.Tones.Select(t => t.Name));
            Assert.Equal("Keys Two", picker.SelectedTone?.Name);
            return Task.FromResult(picker.Result);
        };

        await vm.ImportZenologyAsync(File("My bank.bin", bank));

        Assert.NotNull(shown);
        Assert.Equal("My bank.bin", shown!.FileName);
        Assert.Equal("Keys Two", vm.Name);
        Assert.True(vm.IsDirty);
    }

    [Fact]
    public async Task Cancel_or_a_wrong_file_leaves_the_tone_alone()
    {
        var vm = Editor();
        var rng = new Random(9);
        vm.ShowZenologyPicker = _ => Task.FromResult<ZenologyToneRow?>(null);
        await vm.ImportZenologyAsync(File("two.svz", Svz(Named(RandomRecord(rng), "A"), Named(RandomRecord(rng), "B"))));
        Assert.False(vm.IsDirty);

        await vm.ImportZenologyAsync(File("notes.svz", "not a zenology file at all, sorry"u8.ToArray()));
        Assert.False(vm.IsDirty);
        Assert.NotEqual("", vm.Status);
    }
}
