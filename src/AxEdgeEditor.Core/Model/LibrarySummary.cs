using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// The few bytes the library list needs about a program's parts: which tone each part (and the vocoder carrier) plays
/// – bank MSB, LSB, program change at 00 00–00 02 of [Program Tone n] – and whether parts 1–4 are on – byte 00 00 of
/// [Program Zone n]. Reading only these (9 tiny requests) instead of whole blocks makes the first load ~5x faster.
/// </summary>
public static class LibrarySummary
{
    public static readonly IReadOnlyList<(string Block, int Offset, int Length)> PartBytes =
    [
        .. Enumerable.Range(1, 5).Select(i => ($"Program Tone {i}", 0, 3)),
        .. Enumerable.Range(1, ProgramData.PartCount).Select(i => ($"Program Zone {i}", 0, 1)),
    ];

    /// <summary>The RQ1 requests for <see cref="PartBytes"/> of User Program <paramref name="number"/>.</summary>
    public static IEnumerable<(RolandAddress Address, RolandAddress Size)> PartRequests(int number) =>
        PartBytes.Select(p => (AxEdgeMap.UserProgram(number) + AxEdgeLayout.Program.Single(d => d.Name == p.Block).Offset + p.Offset,
            new RolandAddress(p.Length)));

    /// <summary>True when <paramref name="replies"/> (in <see cref="PartBytes"/> order) differ from <paramref name="program"/>.</summary>
    public static bool Differs(ProgramData program, IReadOnlyList<byte[]> replies) =>
        PartBytes.Select((p, i) => !program.Block(p.Block).Data.AsSpan(p.Offset, p.Length).SequenceEqual(replies[i])).Any(d => d);

    /// <summary>Copies <paramref name="replies"/> into <paramref name="program"/> (without raising change events).</summary>
    public static void Apply(ProgramData program, IReadOnlyList<byte[]> replies)
    {
        for (var i = 0; i < PartBytes.Count; i++)
        {
            var (block, offset, length) = PartBytes[i];
            replies[i].AsSpan(0, length).CopyTo(program.Block(block).Data.AsSpan(offset));
        }
    }
}
