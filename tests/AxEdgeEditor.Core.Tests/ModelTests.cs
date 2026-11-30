using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class ModelTests
{
    /// <summary>A memory image with user programs 1–3 and tones 1–3, like a small backup.</summary>
    internal static List<Dt1Message> SyntheticImage()
    {
        var image = new List<Dt1Message>();
        for (var p = 1; p <= 3; p++)
        {
            foreach (var def in AxEdgeLayout.Program)
            {
                var data = new byte[def.Length];
                if (def.Name == "Program Common")
                {
                    System.Text.Encoding.ASCII.GetBytes($"Prog {p}".PadRight(16)).CopyTo(data, 0);
                    data[0x10] = 100; data[0x11] = 0x07; data[0x12] = 0x08; // tempo 120
                }
                if (def.Name.StartsWith("Program Tone "))
                {
                    data[0] = 87; data[1] = 0; data[2] = (byte)(p - 1); // User Tone p
                    data[3] = 100; data[4] = 64; data[0x15] = 64;
                }
                if (def.Name.StartsWith("Program Zone ")) { data[0] = 1; data[2] = 0; data[3] = 127; data[6] = 1; data[7] = 127; }
                image.Add(new Dt1Message(0x10, AxEdgeMap.UserProgram(p) + def.Offset, data));
            }
        }
        for (var t = 1; t <= 3; t++)
            foreach (var def in AxEdgeLayout.Tone)
            {
                var data = new byte[def.Length];
                if (def.Name == "Tone Common") System.Text.Encoding.ASCII.GetBytes($"Tone {t}".PadRight(16)).CopyTo(data, 0);
                image.Add(new Dt1Message(0x10, AxEdgeMap.UserTone(t) + def.Offset, data));
            }
        return image;
    }

    [Theory]
    [InlineData("C4", 60)]
    [InlineData("C-1", 0)]
    [InlineData("G9", 127)]
    [InlineData("f#2", 42)]
    [InlineData("Db3", 49)]
    [InlineData("64", 64)]
    public void Notes_parse(string text, int expected)
    {
        Assert.True(Notes.TryParse(text, out var n));
        Assert.Equal(expected, n);
        Assert.Equal(Notes.Name(expected), Notes.Name(n));
    }

    [Fact]
    public void Notes_reject_garbage()
    {
        Assert.False(Notes.TryParse("H9", out _));
        Assert.False(Notes.TryParse("C10", out _));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(128)]
    [InlineData(385)]
    [InlineData(459)]
    [InlineData(460)]
    [InlineData(1227)]
    [InlineData(1296)]
    public void Preset_tone_numbers_round_trip(int number) =>
        Assert.Equal(number, ToneRef.Preset(number).PresetToneNumber);

    [Fact]
    public void User_tone_ref_round_trips()
    {
        Assert.Equal(new ToneRef(87, 0, 70), ToneRef.User(71));
        Assert.Equal(256, ToneRef.User(256).UserToneNumber);
    }

    [Fact]
    public void Session_reads_program_from_virtual_unit()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero }, writesEnabled: false);
        var program = session.ReadProgram(2);

        Assert.Equal("Prog 2", program.Name);
        Assert.Equal(120, program.Common.Tempo);
        Assert.Equal(4, program.Parts.Count);
        Assert.Equal(2, program.Parts[0].Tone.UserToneNumber);
        Assert.Equal("Tone 2", session.ReadToneInfo(2).Name);
    }

    [Fact]
    public void Summary_read_gets_name_and_parts_only()
    {
        var unit = new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var before = unit.Requests;

        var summary = session.ReadProgramBlocks(2, AxEdgeLayout.ProgramSummaryBlocks);

        Assert.Equal(10, unit.Requests - before); // 10 of the 25 blocks
        Assert.Equal("Prog 2", summary.Name);
        Assert.Equal(2, summary.Parts[0].Tone.UserToneNumber);
        Assert.True(summary.Parts[0].KeyboardSwitch);
        Assert.All(summary.Block("Program Reverb").Data, b => Assert.Equal(0, b)); // not read: zeros
    }

    [Fact]
    public void Part_setters_clamp_and_report_changes()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        var program = session.ReadProgram(1);
        var changes = new List<ByteChange>();
        program.Changed += changes.Add;

        var part = program.Parts[1];
        part.SetKeyRange(41, 59);
        part.OctaveShift = 9;     // clamps to +3
        part.Pan = -10;
        program.Common.Tempo = 300; // clamps to 250
        program.Name = "Čau";      // non-ASCII → '?'

        Assert.Equal((41, 59), (part.KeyLow, part.KeyHigh));
        Assert.Equal(3, part.OctaveShift);
        Assert.Equal(-10, part.Pan);
        Assert.Equal(250, program.Common.Tempo);
        Assert.Equal("?au", program.Name);
        Assert.Contains(changes, c => c is { Block: "Program Zone 2", Offset: 2 });
        Assert.Contains(changes, c => c is { Block: "Program Common", Offset: 0x11, Length: 2 });
    }

    [Fact]
    public void Writes_are_blocked_when_disabled()
    {
        var unit = new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: false);
        var program = session.ReadProgram(1);

        Assert.Throws<WriteBlockedException>(() => session.SaveProgram(1, program));
        Assert.Throws<WriteBlockedException>(() => session.SelectProgram(2));
        Assert.Empty(unit.Writes);
    }

    [Fact]
    public void Live_edit_and_save_reach_the_virtual_unit()
    {
        var unit = new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero };
        using var session = new AxEdgeSession(unit, writesEnabled: true);
        var program = session.ReadProgram(1);
        program.Changed += c => session.WriteTemporary(program, c);

        program.Parts[0].SetKeyRange(60, 127);
        var temp = session.ReadTemporaryProgram();
        Assert.Equal(60, temp.Parts[0].KeyLow);

        program.Name = "Saved";
        session.SaveProgram(3, program);
        Assert.Equal("Saved", session.ReadProgram(3).Name);
        Assert.Equal("Prog 1", session.ReadProgram(1).Name); // source slot untouched
    }

    [Fact]
    public void Program_round_trips_through_messages()
    {
        using var session = new AxEdgeSession(new VirtualAxEdge(SyntheticImage()) { Latency = TimeSpan.Zero }, false);
        var program = session.ReadProgram(1);
        var copy = ProgramData.FromMessages(AxEdgeMap.UserProgram(7), program.ToMessages(AxEdgeMap.UserProgram(7)));

        foreach (var block in program.Blocks)
            Assert.Equal(block.Data, copy.Block(block.Def.Name).Data);
    }
}
