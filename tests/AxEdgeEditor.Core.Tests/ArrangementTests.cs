using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Files;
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
    public void Insert_shifts_down_to_the_first_empty_slot_and_loses_nothing()
    {
        var plan = new ProgramArrangement(8);
        var external = ArrangementEntry.From(Program("Lucerna Intro"), "Koncert · 8");
        bool IsEmpty(ArrangementEntry e) => e.FromSlot is 6 or 8; // slots 6 and 8 hold INIT programs

        Assert.Equal(6, plan.Insert(3, external, IsEmpty));
        Assert.Equal([1, 2, 0, 3, 4, 5, 7, 8], Order(plan)); // 3–5 shift down into empty 6; 7 and 8 stay
        Assert.Same(external, plan.EntryAt(3));
        Assert.Equal([6], plan.Lost); // only the empty slot is used up
    }

    [Fact]
    public void Insert_without_an_empty_slot_pushes_the_last_program_out()
    {
        var plan = new ProgramArrangement(5);
        Assert.Equal(5, plan.Insert(2, ArrangementEntry.From(Program("New"), "PC"), _ => false));
        Assert.Equal([1, 0, 2, 3, 4], Order(plan));
        Assert.Equal([5], plan.Lost);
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
    public void Apply_writes_an_external_program()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var external = session.ReadProgram(1);
        external.Name = "From PC";
        var plan = new ProgramArrangement(3);
        plan.Replace(2, ArrangementEntry.From(new LibraryProgram(external, new Dictionary<int, ToneData>()), "PC"));

        var result = ArrangementWriter.Apply(session, plan, (_, _) => { });

        Assert.Equal([2], result.Written);
        Assert.Equal("From PC", session.ReadProgram(2).Name);
        Assert.Equal("Prog 1", session.ReadProgram(1).Name);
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

    [Fact]
    public void Library_file_round_trips_programs_and_their_tones()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var file = new ProgramLibraryFile { Name = "Koncert" };
        foreach (var n in new[] { 2, 1, 2 }) // same tone twice: stored once
        {
            var data = session.ReadProgram(n);
            file.Programs.Add(new LibraryProgram(data, LibraryProgram.UserTonesOf(data).ToDictionary(t => t, t => session.ReadTone(t))));
        }
        var path = Path.Combine(Path.GetTempPath(), $"axlib-test-{Guid.NewGuid():N}{ProgramLibraryFile.Extension}");
        try
        {
            file.Save(path);
            var loaded = ProgramLibraryFile.Load(path);
            Assert.Equal("Koncert", loaded.Name);
            Assert.Equal(["Prog 2", "Prog 1", "Prog 2"], loaded.Programs.Select(p => p.Name));
            Assert.Equal("Tone 2", loaded.Programs[0].Tones[2].Name);
            Assert.True(loaded.Programs[1].Tones[1].SameContent(session.ReadTone(1)));
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path), "\"Tone Common\"").Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static LibraryProgram Program(string name)
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var data = session.ReadProgram(1);
        data.Name = name;
        return new LibraryProgram(data, new Dictionary<int, ToneData>());
    }
}
