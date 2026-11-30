using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class ArrangementTests
{
    public ArrangementTests() => Log.Enabled = false;

    private static int[] Order(ProgramArrangement plan) => Enumerable.Range(1, plan.Count).Select(plan.SourceOf).ToArray();

    [Fact]
    public void Move_shifts_the_slots_in_between()
    {
        var plan = new ProgramArrangement(6);
        plan.Move(5, 2);
        Assert.Equal([1, 5, 2, 3, 4, 6], Order(plan));
        Assert.Equal([2, 3, 4, 5], plan.Changes.Select(c => c.Slot));

        plan.Move(2, 5); // and back
        Assert.False(plan.HasChanges);
    }

    [Fact]
    public void Swap_and_copy()
    {
        var plan = new ProgramArrangement(4);
        plan.Swap(1, 4);
        Assert.Equal([4, 2, 3, 1], Order(plan));
        plan.CopyTo(2, 3);
        Assert.Equal([4, 2, 2, 1], Order(plan));
        Assert.Equal([3], plan.Lost);
        plan.Reset();
        Assert.False(plan.HasChanges);
    }

    [Fact]
    public void Apply_backs_up_then_writes_and_verifies()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var plan = new ProgramArrangement(3);
        plan.Swap(1, 3);

        var backedUp = new List<(int Slot, string Name)>();
        var result = ArrangementWriter.Apply(session, plan, (slot, data) => backedUp.Add((slot, data.Name)));

        Assert.Equal([(1, "Prog 1"), (3, "Prog 3")], backedUp);
        Assert.Equal([1, 3], result.Written);
        Assert.Equal("Prog 3", session.ReadProgram(1).Name);
        Assert.Equal("Prog 2", session.ReadProgram(2).Name);
        Assert.Equal("Prog 1", session.ReadProgram(3).Name);
    }

    [Fact]
    public void Apply_skips_slots_that_already_hold_the_same_data()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        session.SaveProgram(3, session.ReadProgram(1)); // 1 and 3 identical
        var writesBefore = unit.Writes.Count;

        var plan = new ProgramArrangement(3);
        plan.Swap(1, 3);
        var result = ArrangementWriter.Apply(session, plan, (_, _) => { });

        Assert.Empty(result.Written);
        Assert.Equal(writesBefore, unit.Writes.Count);
    }
}
