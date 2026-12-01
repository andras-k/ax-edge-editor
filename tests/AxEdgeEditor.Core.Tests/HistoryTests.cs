using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Tests;

public class HistoryTests
{
    private DateTime _now = new(2026, 12, 1, 12, 0, 0);

    private (ProgramData Program, ProgramHistory History) Setup()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        var program = session.ReadProgram(1);
        return (program, new ProgramHistory(program, () => _now));
    }

    private void Later(int ms) => _now = _now.AddMilliseconds(ms);

    [Fact]
    public void Undo_and_redo_restore_bytes_step_by_step()
    {
        var (p, h) = Setup();
        var level = p.Parts[0].Level;
        p.Parts[0].Level = 10;
        Later(2000);
        p.Common.Tempo = 90;

        Assert.Equal(2, h.UndoCount);
        var changes = h.Undo();
        Assert.Equal(120, p.Common.Tempo);
        Assert.Equal("Program Common", Assert.Single(changes).Block);
        h.Undo();
        Assert.Equal(level, p.Parts[0].Level);
        Assert.False(h.CanUndo);

        h.Redo();
        Assert.Equal(10, p.Parts[0].Level);
        h.Redo();
        Assert.Equal(90, p.Common.Tempo);
        Assert.False(h.CanRedo);
    }

    [Fact]
    public void One_action_or_one_slider_drag_is_one_step()
    {
        var (p, h) = Setup();
        var (low, high) = (p.Parts[1].KeyLow, p.Parts[1].KeyHigh);
        p.Parts[1].SetKeyRange(40, 60);          // two bytes at once
        Assert.Equal(1, h.UndoCount);

        Later(2000);
        for (var v = 50; v <= 90; v += 10) { p.Parts[0].Level = v; Later(100); } // dragging
        Assert.Equal(2, h.UndoCount);

        h.Undo();
        Assert.NotEqual(90, p.Parts[0].Level);
        h.Undo();
        Assert.Equal((low, high), (p.Parts[1].KeyLow, p.Parts[1].KeyHigh));
    }

    [Fact]
    public void A_new_edit_clears_redo_and_reset_forgets()
    {
        var (p, h) = Setup();
        p.Parts[0].Level = 10;
        h.Undo();
        Assert.True(h.CanRedo);
        Later(2000);
        p.Parts[0].Pan = 5;
        Assert.False(h.CanRedo);

        h.Reset();
        Assert.False(h.CanUndo);
        Assert.Equal(5, p.Parts[0].Pan);
    }
}
