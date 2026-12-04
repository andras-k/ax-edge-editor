using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Files;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

/// <summary>Program MFX 5 (the vocoder carrier's effect, 00 38 00), and programs saved before the editor knew it.</summary>
public class CarrierMfxTests
{
    private static ProgramData Full(int carrierMfxType)
    {
        var program = new ProgramData(AxEdgeLayout.Program.Select(d => new BlockData(d, new byte[d.Length])));
        program.Common.Name = "Voc Lead";
        program.CarrierMfx.Type = carrierMfxType;
        return program;
    }

    /// <summary>The messages of a .syx written by an older version: every block but the carrier MFX.</summary>
    private static List<(RolandAddress, byte[])> OldMessages(int number) =>
        Full(0).ToMessages(AxEdgeMap.UserProgram(number))
            .Where(m => m.Address.Value != (AxEdgeMap.UserProgram(number) + new RolandAddress(0x38 << 7)).Value).ToList();

    [Fact]
    public void The_carrier_mfx_is_part_of_every_program()
    {
        var program = Full(39);
        var messages = program.ToMessages(AxEdgeMap.UserProgram(1)).ToList();
        Assert.Equal(26, messages.Count);
        Assert.Contains(messages, m => m.Address.ToString() == "10 00 38 00" && m.Data.Length == 144 && m.Data[0] == 39);
        Assert.False(program.IsStandIn(AxEdgeLayout.CarrierMfx));
    }

    [Fact]
    public void An_older_backup_gets_a_stand_in_that_is_never_written()
    {
        var program = ProgramData.FromMessages(AxEdgeMap.UserProgram(4), OldMessages(4));

        Assert.True(program.IsStandIn(AxEdgeLayout.CarrierMfx));
        Assert.Equal(0, program.CarrierMfx.Type);
        Assert.True(program.CarrierMfx.Switch);
        Assert.Equal(0, program.CarrierMfx.Parameter(1));
        Assert.Equal(25, program.ToMessages(AxEdgeMap.UserProgram(4)).Count());
        Assert.True(program.Clone().IsStandIn(AxEdgeLayout.CarrierMfx));
    }

    [Fact]
    public void Editing_the_stand_in_makes_it_real()
    {
        var program = ProgramData.FromMessages(AxEdgeMap.UserProgram(4), OldMessages(4));
        program.CarrierMfx.Type = 12;
        Assert.False(program.IsStandIn(AxEdgeLayout.CarrierMfx));
        Assert.Equal(26, program.ToMessages(AxEdgeMap.UserProgram(4)).Count());
    }

    [Fact]
    public void Other_missing_blocks_are_still_an_error()
    {
        var messages = OldMessages(1).Skip(1); // no Program Common either
        Assert.Throws<InvalidDataException>(() => ProgramData.FromMessages(AxEdgeMap.UserProgram(1), messages));
    }

    [Fact]
    public void Saving_an_older_program_keeps_the_slots_carrier_mfx()
    {
        var image = Full(39).ToMessages(AxEdgeMap.UserProgram(7)).Select(m => new Dt1Message(0x10, m.Address, m.Data));
        using var session = new AxEdgeSession(new VirtualAxEdge(image) { Latency = TimeSpan.Zero }, writesEnabled: true);
        var old = ProgramData.FromMessages(AxEdgeMap.UserProgram(7), OldMessages(7));
        old.Common.Name = "From 2025";

        session.SaveProgramVerified(7, old);

        var stored = session.ReadProgram(7);
        Assert.Equal("From 2025", stored.Name);
        Assert.Equal(39, stored.CarrierMfx.Type);
        // the program now holds what the slot has, so it is complete again
        Assert.False(old.IsStandIn(AxEdgeLayout.CarrierMfx));
        Assert.Equal(39, old.CarrierMfx.Type);
    }

    [Fact]
    public void A_virtual_unit_from_an_older_backup_answers_for_the_carrier_mfx()
    {
        var image = OldMessages(3).Select(m => new Dt1Message(0x10, m.Item1, m.Item2));
        using var session = new AxEdgeSession(new VirtualAxEdge(image) { Latency = TimeSpan.Zero }, writesEnabled: false);
        var program = session.ReadProgram(3);
        Assert.False(program.IsStandIn(AxEdgeLayout.CarrierMfx));
        Assert.True(program.CarrierMfx.Switch);
    }

    [Fact]
    public void An_older_library_file_loads_and_does_not_invent_the_block()
    {
        var dir = Directory.CreateTempSubdirectory("axedge-lib-").FullName;
        try
        {
            var path = Path.Combine(dir, "old.axlib");
            var file = new ProgramLibraryFile { Name = "Old" };
            file.Programs.Add(new LibraryProgram(ProgramData.FromMessages(AxEdgeMap.UserProgram(1), OldMessages(1)), new Dictionary<int, ToneData>()));
            file.Save(path);
            Assert.DoesNotContain("Program MFX 5", File.ReadAllText(path));

            var loaded = ProgramLibraryFile.Load(path).Programs.Single().Data;
            Assert.True(loaded.IsStandIn(AxEdgeLayout.CarrierMfx));
            Assert.Equal("Voc Lead", loaded.Name);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
