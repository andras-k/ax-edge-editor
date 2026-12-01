using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class PipelineTests
{
    private static (VirtualAxEdge Unit, AxEdgeSession Session) Connect()
    {
        var unit = new VirtualAxEdge(ModelTests.SyntheticImage()) { Latency = TimeSpan.Zero };
        return (unit, new AxEdgeSession(unit, writesEnabled: false) { PipelineWindow = 4 });
    }

    [Fact]
    public void Pipelined_reads_match_one_by_one_reads()
    {
        var (unit, session) = Connect();
        using var _ = session;
        var common = AxEdgeLayout.Program.Single(d => d.Name == "Program Common");
        var requests = Enumerable.Range(1, 3).Select(n => (AxEdgeMap.UserProgram(n), common.Size))
            .Concat(Enumerable.Range(1, 3).SelectMany(LibrarySummary.PartRequests)).ToList();

        var before = unit.Requests;
        var progress = new List<int>();
        var pipelined = session.ReadPipelined(requests, (done, _) => progress.Add(done));

        Assert.Equal(requests.Count, unit.Requests - before); // nothing had to be read again
        Assert.Equal([4, 8, 12, 16, 20, 24, 28, 30], progress); // windows of 4
        for (var i = 0; i < requests.Count; i++)
            Assert.Equal(session.ReadPipelined([requests[i]])[0], pipelined[i]);
        Assert.Equal("Prog 2", AxEdgeMap.DecodeName(pipelined[1]));
    }

    [Fact]
    public void Tone_infos_pipelined()
    {
        var (_, session) = Connect();
        using var _ = session;
        var infos = session.ReadToneInfos([1, 2, 3]);
        Assert.Equal(["Tone 1", "Tone 2", "Tone 3"], infos.Select(t => t.Name));
        Assert.Equal(session.ReadToneInfo(2), infos[1]);
    }

    [Fact]
    public void Library_summary_reads_only_the_part_bytes()
    {
        var (unit, session) = Connect();
        using var _ = session;
        var requests = LibrarySummary.PartRequests(2).ToList();
        Assert.Equal(9, requests.Count);
        Assert.Equal(5 * 3 + 4 * 1, requests.Sum(r => r.Size.Value));

        var replies = session.ReadPipelined(requests);
        var empty = ProgramData.Partial([]);
        Assert.True(LibrarySummary.Differs(empty, replies));
        LibrarySummary.Apply(empty, replies);
        Assert.False(LibrarySummary.Differs(empty, replies));

        var whole = session.ReadProgram(2);
        Assert.False(LibrarySummary.Differs(whole, replies));
        Assert.Equal(whole.Parts.Select(p => p.Tone), empty.Parts.Select(p => p.Tone));
        Assert.Equal(whole.Carrier.Tone, empty.Carrier.Tone);
        Assert.Equal(whole.Parts.Select(p => p.KeyboardSwitch), empty.Parts.Select(p => p.KeyboardSwitch));
    }

    [Fact]
    public void Whole_program_and_tone_are_read_pipelined_without_retries()
    {
        var (unit, session) = Connect();
        using var _ = session;
        session.PipelineWindow = 32;

        var before = unit.Requests;
        var program = session.ReadProgram(2);
        Assert.Equal(AxEdgeLayout.Program.Count, unit.Requests - before);
        Assert.Equal("Prog 2", program.Name);

        before = unit.Requests;
        var tone = session.ReadTone(3);
        Assert.Equal(AxEdgeLayout.Tone.Count, unit.Requests - before);
        Assert.Equal("Tone 3", tone.Name);
    }
}
