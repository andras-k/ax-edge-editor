using System.Text.Json;
using System.Text.Json.Serialization;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Backup;

public sealed record BackupProgress(string Phase, int Done, int Total, string Item);

public sealed class BackupManifest
{
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public string? Firmware { get; set; }
    public string Source { get; init; } = "";
    public string? SystemFile { get; set; }
    public List<ProgramEntry> Programs { get; } = [];
    public List<ToneEntry> Tones { get; } = [];
    public List<string> Errors { get; } = [];

    public sealed record ProgramEntry(int Number, string Name, string File, List<string> Tones, List<int> UserTones);
    public sealed record ToneEntry(int Number, string Name, int Category, string File);

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

/// <summary>
/// Full read-only backup of the unit into a folder:
///   system.syx, programs/P001 Name.syx, tones/T0001 Name.syx, manifest.json
/// Each .syx holds one DT1 per block, at the slot's absolute address.
/// </summary>
public sealed class BackupWriter(AxEdgeReader reader)
{
    /// <summary>Stop after this many failed blocks in a row (cable unplugged, unit busy...).</summary>
    public int MaxConsecutiveFailures { get; set; } = 5;

    public event Action<BackupProgress>? Progress;

    /// <summary>Checked between slots; a cancelled backup leaves an incomplete folder without manifest.json.</summary>
    public CancellationToken Cancellation { get; init; }

    public BackupManifest Run(string folder, IEnumerable<int> programs, IEnumerable<int> tones, bool includeSystem = true)
    {
        var programList = programs.ToList();
        var toneList = tones.ToList();
        Directory.CreateDirectory(Path.Combine(folder, "programs"));
        Directory.CreateDirectory(Path.Combine(folder, "tones"));

        var manifest = new BackupManifest { Source = "AX-Edge" };
        var identity = reader.RequestIdentity();
        manifest.Firmware = identity is null ? null : Convert.ToHexString(identity.SoftwareRevision);
        var failures = 0;

        if (includeSystem)
        {
            Progress?.Invoke(new("System", 0, 1, "System"));
            var blocks = ReadAll(AxEdgeMap.System, AxEdgeLayout.System, "System", manifest, ref failures);
            SysExFile.Write(Path.Combine(folder, "system.syx"), blocks.Select(b => (b.Address, b.Data)));
            manifest.SystemFile = "system.syx";
            Progress?.Invoke(new("System", 1, 1, "System"));
        }

        for (var i = 0; i < programList.Count; i++)
        {
            Cancellation.ThrowIfCancellationRequested();
            var n = programList[i];
            var blocks = ReadAll(AxEdgeMap.UserProgram(n), AxEdgeLayout.Program, $"P{n:000}", manifest, ref failures);
            var common = blocks.FirstOrDefault(b => b.Def.Name == "Program Common");
            var name = common is null ? "" : AxEdgeMap.DecodeName(common.Data);
            var toneBlocks = blocks.Where(b => b.Def.Name.StartsWith("Program Tone ")).ToList();

            var file = Path.Combine("programs", $"P{n:000} {SafeFileName(name)}.syx");
            SysExFile.Write(Path.Combine(folder, file), blocks.Select(b => (b.Address, b.Data)));
            manifest.Programs.Add(new(n, name, file,
                toneBlocks.Select(b => AxEdgeLayout.DescribeToneReference(b.Data)).ToList(),
                toneBlocks.Select(b => AxEdgeLayout.UserToneNumber(b.Data)).OfType<int>().Distinct().ToList()));
            Progress?.Invoke(new("Programs", i + 1, programList.Count, $"P{n:000} {name}"));
        }

        for (var i = 0; i < toneList.Count; i++)
        {
            Cancellation.ThrowIfCancellationRequested();
            var n = toneList[i];
            var blocks = ReadAll(AxEdgeMap.UserTone(n), AxEdgeLayout.Tone, $"T{n:0000}", manifest, ref failures);
            var common = blocks.FirstOrDefault(b => b.Def.Name == "Tone Common");
            var name = common is null ? "" : AxEdgeMap.DecodeName(common.Data);
            var category = common is null ? -1 : common.Data[AxEdgeMap.NameLength];

            var file = Path.Combine("tones", $"T{n:0000} {SafeFileName(name)}.syx");
            SysExFile.Write(Path.Combine(folder, file), blocks.Select(b => (b.Address, b.Data)));
            manifest.Tones.Add(new(n, name, category, file));
            Progress?.Invoke(new("Tones", i + 1, toneList.Count, $"T{n:0000} {name}"));
        }

        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            JsonSerializer.Serialize(manifest, BackupManifest.JsonOptions));
        return manifest;
    }

    private List<ReadBlock> ReadAll(RolandAddress baseAddress, IEnumerable<BlockDef> layout, string label,
        BackupManifest manifest, ref int failures)
    {
        var defs = layout.ToList();
        // fast path: all blocks pipelined (the unit answers them in order); on any trouble fall back to one by one
        try
        {
            var data = reader.ReadMany(defs.Select(d => (baseAddress + d.Offset, d.Size)).ToList());
            failures = 0;
            return defs.Select((d, i) => new ReadBlock(d, baseAddress + d.Offset, data[i])).ToList();
        }
        catch (TimeoutException) { }

        var result = new List<ReadBlock>();
        foreach (var def in defs)
        {
            var address = baseAddress + def.Offset;
            byte[]? data = null;
            for (var attempt = 0; attempt < 2 && data is null; attempt++)
            {
                try { data = reader.Read(address, def.Size); }
                catch (TimeoutException) { }
            }

            if (data is null)
            {
                manifest.Errors.Add($"{label} {def.Name} @ {address}: no reply");
                if (++failures >= MaxConsecutiveFailures)
                    throw new IOException($"{failures} blocks in a row failed (last: {label} {def.Name}). Aborting backup.");
                continue;
            }
            failures = 0;
            result.Add(new ReadBlock(def, address, data));
        }
        return result;
    }

    public static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['?', '*', ':', '"', '<', '>', '|', '/', '\\']).ToHashSet();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return safe.Length == 0 ? "untitled" : safe;
    }
}
