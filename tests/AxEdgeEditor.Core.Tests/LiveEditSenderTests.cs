using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class LiveEditSenderTests
{
    public LiveEditSenderTests() => Log.Enabled = false;

    [Fact]
    public async Task Slider_drag_is_coalesced_and_ends_on_the_last_value()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var program = session.ReadProgram(1);
        using var live = new LiveEditSender(session, program) { Interval = TimeSpan.FromMilliseconds(40) };
        program.Changed += live.Enqueue;

        // drag part 1 level 0 → 60 (61 changes)
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var v = 0; v <= 60; v++)
        {
            program.Parts[0].Level = v;
            await Task.Delay(2);
        }
        program.Parts[1].KeyboardSwitch = false; // a different block in the same burst
        var dragMs = sw.ElapsedMilliseconds;
        await Task.Delay(300);

        var writes = unit.Writes.ToList();
        // at most one batch per 40 ms interval (+ a final one), each batch ≤ 2 blocks – far fewer than 62
        var maxWrites = (int)(dragMs / 40 + 2) * 2;
        Assert.InRange(writes.Count, 1, Math.Min(maxWrites, 40));
        var temp = session.ReadTemporaryProgram();
        Assert.Equal(60, temp.Parts[0].Level);
        Assert.False(temp.Parts[1].KeyboardSwitch);
        Assert.All(writes, w => Assert.True(w.Address.Value >= AxEdgeMap.TemporaryProgram.Value));
    }

    [Fact]
    public void Differences_cover_only_the_changed_bytes_per_block()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var saved = session.ReadProgram(1);
        var edited = saved.Clone();
        Assert.Empty(LiveEditSender.Differences(saved, edited));

        edited.Parts[0].Level = saved.Parts[0].Level == 10 ? 11 : 10;
        edited.Parts[2].KeyboardSwitch = !saved.Parts[2].KeyboardSwitch;
        var diff = LiveEditSender.Differences(saved, edited).ToList();

        Assert.Equal(2, diff.Count);
        Assert.All(diff, d => Assert.Equal(1, d.Length));
        Assert.Equal(diff, LiveEditSender.Differences(edited, saved));
    }

    [Fact]
    public async Task Ab_switch_plays_the_saved_version_and_back_sending_only_the_differences()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var saved = session.ReadProgram(1);
        var edited = saved.Clone();
        using var live = new LiveEditSender(session, edited) { Interval = TimeSpan.FromMilliseconds(10) };
        edited.Changed += live.Enqueue;
        live.EnqueueAll();
        edited.Parts[0].Level = saved.Parts[0].Level == 10 ? 11 : 10;
        edited.Name = "Edited";
        await Task.Delay(200);
        Assert.Equal("Edited", session.ReadTemporaryProgram().Name);

        unit.Writes.Clear();
        live.SwitchTo(saved); // B: the saved version
        Assert.Same(saved, live.Source);
        await Task.Delay(200);
        var temp = session.ReadTemporaryProgram();
        Assert.Equal(saved.Name, temp.Name);
        Assert.Equal(saved.Parts[0].Level, temp.Parts[0].Level);
        // the name and the part level only, not the whole program
        Assert.InRange(unit.Writes.Sum(w => w.Data.Length), 2, 16 + 1);

        live.SwitchTo(edited); // A: the edits again
        await Task.Delay(200);
        temp = session.ReadTemporaryProgram();
        Assert.Equal("Edited", temp.Name);
        Assert.Equal(edited.Parts[0].Level, temp.Parts[0].Level);
    }
}
