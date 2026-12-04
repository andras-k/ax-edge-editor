using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ToneWriteTests
{
    public ToneWriteTests() => Log.Enabled = false;

    private static (VirtualAxEdge Unit, AxEdgeSession Session) Connect()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        return (unit, new AxEdgeSession(unit, writesEnabled: true));
    }

    private static ToneParameter Cutoff => ToneParameters.All.Single(p => p.Section == "FILTER" && p.Label == "CUTOFF");

    [Fact]
    public void Read_tone_returns_an_editable_copy()
    {
        var (_, session) = Connect();
        using var _ = session;
        var a = session.ReadTone(2);
        Cutoff.Set(a, 321);
        Assert.NotEqual(321, Cutoff.Get(session.ReadTone(2)));
    }

    [Fact]
    public void Saving_a_tone_writes_the_slot_and_updates_the_cache()
    {
        var (unit, session) = Connect();
        using var _ = session;
        var tone = session.ReadTone(2);
        Cutoff.Set(tone, 700, partial: 2);
        tone.Block("Tone Common").SetAscii(0, 16, "Edited");

        session.SaveToneVerified(2, tone);

        Assert.All(unit.Writes, w => Assert.InRange(w.Address.Value, AxEdgeMap.UserTone(2).Value, AxEdgeMap.UserTone(3).Value - 1));
        var again = session.ReadTone(2);
        Assert.Equal("Edited", again.Name);
        Assert.Equal(700, Cutoff.Get(again, 2));
        Assert.Equal("Tone 3", session.ReadTone(3).Name);
    }

    [Fact]
    public void Saving_is_blocked_in_read_only_mode()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        Assert.Throws<WriteBlockedException>(() => session.SaveToneVerified(1, session.ReadTone(1)));
    }

    [Fact]
    public async Task Audition_plays_edits_on_a_temporary_tone_and_restores_the_part()
    {
        var (unit, session) = Connect();
        using var _ = session;
        var before = session.ReadTemporaryProgram().Parts[0].Tone;
        var tone = session.ReadTone(3);

        using (var audition = new ToneAudition(session, tone, number: 3, part: 1))
        {
            Assert.Equal(ToneRef.User(3), session.ReadTemporaryProgram().Parts[0].Tone);
            Cutoff.Set(tone, 555, partial: 1);
            await Eventually.True(() => Cutoff.Get(session.ReadTemporaryTone(1), 1) == 555);
            Assert.Equal(555, Cutoff.Get(session.ReadTemporaryTone(1), 1));
            Assert.Equal("Tone 3", session.ReadTemporaryTone(1).Name);
        }

        Assert.Equal(before, session.ReadTemporaryProgram().Parts[0].Tone);
        // nothing went to user memory
        Assert.DoesNotContain(unit.Writes, w => w.Address.Value >= AxEdgeMap.UserProgramBase.Value);
    }
}
