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
}
