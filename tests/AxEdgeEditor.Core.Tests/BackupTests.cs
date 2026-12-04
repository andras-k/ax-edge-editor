using System.Text.Json;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Tests;

public class BackupTests
{
    [Theory]
    [MemberData(nameof(Layouts))]
    public void Layout_blocks_do_not_overlap(string name, IReadOnlyList<BlockDef> layout)
    {
        var ordered = layout.OrderBy(b => b.Offset.Value).ToList();
        for (var i = 1; i < ordered.Count; i++)
            Assert.True(ordered[i - 1].Offset.Value + ordered[i - 1].Length <= ordered[i].Offset.Value,
                $"{name}: {ordered[i - 1].Name} overlaps {ordered[i].Name}");
    }

    public static TheoryData<string, IReadOnlyList<BlockDef>> Layouts => new()
    {
        { "Program", AxEdgeLayout.Program },
        { "Tone", AxEdgeLayout.Tone },
        { "System", AxEdgeLayout.System },
    };

    [Fact]
    public void FindLatest_returns_null_for_a_folder_it_cannot_read()
    {
        // like macOS's /private/var/backups (root only), met when walking up from a translocated app
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;
        var root = Directory.CreateTempSubdirectory("axedge-locked-").FullName;
        try
        {
            File.SetUnixFileMode(root, UnixFileMode.None);
            Assert.Null(BackupReader.FindLatest(root));
        }
        finally
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Layout_has_expected_block_counts_and_sizes()
    {
        Assert.Equal(26, AxEdgeLayout.Program.Count);
        Assert.Equal(33, AxEdgeLayout.Tone.Count);
        Assert.Equal(158, AxEdgeLayout.Tone.Single(b => b.Name == "Partial LFO 1").Length);
        Assert.Equal(144, AxEdgeLayout.Program.Single(b => b.Name == "Program IFX").Length);
        Assert.Equal(0x2D, AxEdgeLayout.Tone.Single(b => b.Name == "Partial Pitch Env 1").Length);
        Assert.Equal(0x2C, AxEdgeLayout.Tone.Single(b => b.Name == "Partial Filter Env 1").Length);
        Assert.Equal("00 00 36 00", AxEdgeLayout.Program.Single(b => b.Name == "Program MFX 4").Offset.ToString());
        Assert.Equal("00 00 38 00", AxEdgeLayout.Program.Single(b => b.Name == "Program MFX 5").Offset.ToString());
    }

    [Fact]
    public void Tone_reference_is_decoded()
    {
        Assert.Equal("User Tone 0001", AxEdgeLayout.DescribeToneReference([87, 0, 0]));
        Assert.Equal("User Tone 0256", AxEdgeLayout.DescribeToneReference([87, 1, 127]));
        Assert.Equal(129, AxEdgeLayout.UserToneNumber([87, 1, 0]));
        Assert.Null(AxEdgeLayout.UserToneNumber([87, 64, 3]));
    }

    [Fact]
    public void SysEx_file_round_trips()
    {
        var path = Path.GetTempFileName();
        try
        {
            var a = AxEdgeMap.UserProgram(3);
            var b = AxEdgeMap.UserProgram(3) + RolandAddress.FromBytes(0, 0, 0x30, 0);
            SysExFile.Write(path, [(a, [1, 2, 3]), (b, Enumerable.Repeat((byte)0x7F, 144).ToArray())]);

            var read = SysExFile.Read(path);
            Assert.Equal(2, read.Count);
            Assert.Equal(a, read[0].Address);
            Assert.Equal([1, 2, 3], read[0].Data);
            Assert.Equal(144, read[1].Data.Length);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("MelSiMeRad????", "MelSiMeRad____")]
    [InlineData("U-A /Mod", "U-A _Mod")]
    [InlineData("", "untitled")]
    public void File_names_are_sanitised(string name, string expected) =>
        Assert.Equal(expected, BackupWriter.SafeFileName(name));

    [Fact]
    public void Backup_writes_syx_per_slot_and_manifest()
    {
        var folder = Path.Combine(Path.GetTempPath(), "axedge-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var reader = new AxEdgeReader(new EmulatedUnit()) { Timeout = TimeSpan.FromMilliseconds(200) };
            var manifest = new BackupWriter(reader).Run(folder, [1, 2], [1]);

            Assert.Empty(manifest.Errors);
            Assert.Equal("00010001", manifest.Firmware);
            Assert.Equal("Prog 1", manifest.Programs[0].Name);
            Assert.Equal("User Tone 0001", manifest.Programs[0].Tones[0]);
            Assert.Equal([1], manifest.Programs[0].UserTones);
            Assert.Equal("Tone 1", manifest.Tones[0].Name);

            var programFile = Path.Combine(folder, manifest.Programs[0].File);
            Assert.Equal(AxEdgeLayout.Program.Count, SysExFile.Read(programFile).Count);
            Assert.True(File.Exists(Path.Combine(folder, "system.syx")));

            var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
            Assert.Equal(2, json.RootElement.GetProperty("Programs").GetArrayLength());
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Answers Identity Request and any RQ1 like the unit would (names in Common blocks, tone ref 87/0/0).</summary>
    private sealed class EmulatedUnit : IMidiTransport
    {
        public string Name => "emulated";
        public event Action<byte[]>? SysExReceived;

        public void SendSysEx(byte[] message)
        {
            if (message[1] == 0x7E)
            {
                SysExReceived?.Invoke([0xF0, 0x7E, 0x7F, 0x06, 0x02, 0x41, 0x52, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0xF7]);
                return;
            }

            var address = RolandAddress.FromBytes(message.AsSpan(8, 4));
            var size = RolandAddress.FromBytes(message.AsSpan(12, 4)).Value;
            var data = new byte[size];
            var bytes = address.ToBytes();

            if (bytes[2] == 0 && bytes[3] == 0 && bytes[0] is >= 0x10 and < 0x13)
                Name16($"Prog {(bytes[0] - 0x10) * 128 + bytes[1] + 1}").CopyTo(data, 0);
            else if (bytes[2] == 0 && bytes[3] == 0 && bytes[0] is >= 0x20 and < 0x24)
                Name16($"Tone {((bytes[0] - 0x20) * 128 + bytes[1]) / 2 + 1}").CopyTo(data, 0);
            else if (bytes[2] is >= 0x10 and <= 0x14 && bytes[0] is >= 0x10 and < 0x13)
                data[0] = 87; // Program Tone -> User Tone 0001

            // Split like the unit does: packets of max 256 bytes.
            for (var off = 0; off < size; off += 256)
                SysExReceived?.Invoke(SysExFile.BuildDt1(address + off, data.AsSpan(off, Math.Min(256, size - off))));
        }

        private static byte[] Name16(string s) => System.Text.Encoding.ASCII.GetBytes(s.PadRight(16));
        public void Dispose() { }
    }
}
