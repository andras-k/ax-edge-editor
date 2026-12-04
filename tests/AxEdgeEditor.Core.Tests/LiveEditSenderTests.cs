using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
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
        await Eventually.True(() => session.ReadTemporaryProgram() is var t && t.Parts[0].Level == 60 && !t.Parts[1].KeyboardSwitch);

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
    public async Task Ab_switch_sends_only_the_differences_both_ways()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var saved = session.ReadProgram(1);
        var program = saved.Clone(); // what the editor edits and live edit sends
        using var live = new LiveEditSender(session, program) { Interval = TimeSpan.FromMilliseconds(10) };
        program.Changed += live.Enqueue;
        live.EnqueueAll();
        program.Parts[0].Level = saved.Parts[0].Level == 10 ? 11 : 10;
        program.Name = "Edited";
        await Eventually.True(() => session.ReadTemporaryProgram() is var t && t.Name == "Edited" && t.Parts[0].Level == program.Parts[0].Level);
        Assert.Equal("Edited", session.ReadTemporaryProgram().Name);

        // B: the saved bytes go into the program the way the editor puts them there (no Changed, no undo step)
        void Show(ProgramData version)
        {
            foreach (var change in LiveEditSender.Differences(program, version).ToList())
            {
                Array.Copy(version.Block(change.Block).Data, change.Offset, program.Block(change.Block).Data, change.Offset, change.Length);
                live.Enqueue(change);
            }
        }
        var edits = program.Clone();
        unit.Writes.Clear();
        Show(saved);
        await Eventually.True(() => session.ReadTemporaryProgram() is var t && t.Name == saved.Name && t.Parts[0].Level == saved.Parts[0].Level);
        var temp = session.ReadTemporaryProgram();
        Assert.Equal(saved.Name, temp.Name);
        Assert.Equal(saved.Parts[0].Level, temp.Parts[0].Level);
        Assert.Empty(LiveEditSender.Differences(saved, program));
        // the name and the part level only, not the whole program
        Assert.InRange(unit.Writes.Sum(w => w.Data.Length), 2, 16 + 1);

        Show(edits); // A: the edits again
        await Eventually.True(() => session.ReadTemporaryProgram() is var t && t.Name == "Edited" && t.Parts[0].Level == edits.Parts[0].Level);
        temp = session.ReadTemporaryProgram();
        Assert.Equal("Edited", temp.Name);
        Assert.Equal(edits.Parts[0].Level, temp.Parts[0].Level);
    }
}
