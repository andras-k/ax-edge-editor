using AxEdgeEditor.App.Services;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Tests;

[Collection("WaveLibrary")] // AXEDGE_WAVES and the loaded list are global
public class WaveBrowserTests
{
    private static readonly WaveList Sample = new(
    [
        Bank(WaveBank.Internal, 10, "INT-A", "Saw 1", "Square 1", "Lead Wave 1"),
        Bank(WaveBank.Internal, 8, "INT-B", "Piano 1 L", "Piano 1 R", "Clav 1", "Kick 1", "Grand1 L p A", "Grand1 R p A"),
        Bank(WaveBank.Expansion, 1009, "EXZ009", "F.Str mp A L", "F.Str mp A R"),
    ], "EXZ009:SymphStr");

    private static WaveBank Bank(int type, int id, string label, params string[] names) =>
        new(type, id, label, "", names.Select((n, i) => new WaveEntry(i + 1, n)).ToList());

    private static ToneData EmptyTone() => new(AxEdgeLayout.Tone.Select(d => new BlockData(d, new byte[d.Length])));

    public WaveBrowserTests() => WaveBrowserViewModel.Forget();

    [Fact]
    public void Opens_on_the_partials_wave()
    {
        var vm = new WaveBrowserViewModel(Sample, WaveBank.KeyOf(0, 8), 3, "Clav 1", "t", false, null);

        Assert.Equal("INT-B", vm.SelectedBank?.Label);
        Assert.Equal("Clav 1", vm.SelectedWave?.Name);
        Assert.Equal(3, vm.Banks.Count);
        Assert.Equal(6, vm.Categories[0].Count);
        Assert.Equal(4, vm.Categories.Single(c => c.Category == WaveCategories.Piano).Count);
    }

    [Fact]
    public void Category_and_search_narrow_the_list()
    {
        var vm = new WaveBrowserViewModel(Sample, WaveBank.KeyOf(0, 8), 1, "", "t", false, null);
        vm.SelectedCategory = vm.Categories.Single(c => c.Category == WaveCategories.Piano);
        Assert.Equal(["Piano 1 L", "Piano 1 R", "Grand1 L p A", "Grand1 R p A"], vm.Waves.Select(w => w.Name));
        vm.Search = "grand";
        Assert.Equal(["Grand1 L p A", "Grand1 R p A"], vm.Waves.Select(w => w.Name));
        vm.Search = "zzz";
        Assert.True(vm.IsEmpty);
        Assert.Equal(Resources.Strings.WbNoMatch, vm.EmptyMessage);
    }

    [Fact]
    public void Wave_R_offers_only_the_bank_of_wave_L()
    {
        var vm = new WaveBrowserViewModel(Sample, WaveBank.KeyOf(1, 1009), 2, "", "t", true, null);
        Assert.Equal(["EXZ009"], vm.Banks.Select(b => b.Label));
    }

    [Fact]
    public void Without_a_list_and_a_unit_it_says_where_names_come_from()
    {
        var vm = new WaveBrowserViewModel(WaveList.Empty, WaveBank.KeyOf(0, 10), 1, "INT-A #1", "t", false, null);
        Assert.Empty(vm.Banks);
        Assert.False(vm.NeedsList);
        Assert.Equal(Resources.Strings.WbNeedsUnit, vm.EmptyMessage);
    }

    [Fact]
    public async Task Opening_without_a_list_reads_it_from_the_unit()
    {
        var vm = new WaveBrowserViewModel(WaveList.Empty, WaveBank.KeyOf(0, 10), 2, "", "t", false,
            (_, progress) => { progress(1, 1); return Task.FromResult(Sample); });
        Assert.True(vm.NeedsList);
        await vm.LoadAsync();
        Assert.Equal("Square 1", vm.SelectedWave?.Name);
        Assert.False(vm.IsReading);
    }

    [Fact]
    public void Picking_wave_L_sets_the_bank_and_its_stereo_partner()
    {
        var tone = EmptyTone();
        var exz = Sample.Banks[2];
        WaveFields.Apply(tone, 2, new WavePick(exz, exz.Waves[0]), right: false);

        Assert.Equal((1, 1009, 1), WaveFields.Of(tone, 2, right: false));
        Assert.Equal(2, WaveFields.Right.Get(tone, 2));
        Assert.Equal(0, WaveFields.Left.Get(tone, 1)); // other partials untouched

        var intA = Sample.Banks[0];
        WaveFields.Apply(tone, 2, new WavePick(intA, intA.Waves[1]), right: false);
        Assert.Equal((0, 10, 2), WaveFields.Of(tone, 2, right: false));
        Assert.Equal(0, WaveFields.Right.Get(tone, 2)); // mono wave: R off
    }

    [Fact]
    public void Picking_wave_R_changes_only_R()
    {
        var tone = EmptyTone();
        var intB = Sample.Banks[1];
        WaveFields.Apply(tone, 1, new WavePick(intB, intB.Waves[0]), right: false);
        WaveFields.Apply(tone, 1, new WavePick(intB, intB.Waves[5]), right: true);
        Assert.Equal((0, 8, 1), WaveFields.Of(tone, 1, right: false));
        Assert.Equal(6, WaveFields.Right.Get(tone, 1));
    }

    [Theory]
    [InlineData("Piano 1 L", "Piano 1 R")]
    [InlineData("Grand1 L p A", "Grand1 R p A")]
    [InlineData("Clav 1", null)]
    public void Finds_the_stereo_partner(string left, string? right)
    {
        var bank = Sample.Banks[1];
        Assert.Equal(right, WaveFields.StereoPartner(bank, bank.Waves.Single(w => w.Name == left))?.Name);
    }

    [Fact]
    public async Task Wave_names_are_cached_and_read_again_when_expansions_change()
    {
        Log.Enabled = false;
        var file = Path.Combine(Path.GetTempPath(), $"axedge-waves-{Guid.NewGuid():N}.json");
        Environment.SetEnvironmentVariable("AXEDGE_WAVES", file);
        try
        {
            WaveLibrary.Reset();
            Assert.Equal(0, WaveLibrary.Current.Count);
            var unit = new VirtualAxEdge(EmptyImage()) { Latency = TimeSpan.Zero };
            using (var session = new AxEdgeSession(unit, writesEnabled: false))
            {
                var list = await WaveLibrary.EnsureAsync(session);
                Assert.Equal(VirtualAxEdge.SampleWaves.Count, list.Count);
            }
            Assert.True(File.Exists(file));

            WaveLibrary.Reset();
            Assert.Equal(VirtualAxEdge.SampleWaves.Count, WaveLibrary.Current.Count); // from the file

            // another unit with other expansions: the cached list is replaced
            var other = new VirtualAxEdge(EmptyImage()) { Latency = TimeSpan.Zero, Waves = Sample };
            using (var session = new AxEdgeSession(other, writesEnabled: false))
                Assert.Equal("EXZ009", (await WaveLibrary.EnsureAsync(session)).Banks[^1].Label);
            Assert.Empty(other.Writes);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AXEDGE_WAVES", null);
            WaveLibrary.Reset();
            File.Delete(file);
        }
    }

    private static IEnumerable<Dt1Message> EmptyImage() => [];
}
