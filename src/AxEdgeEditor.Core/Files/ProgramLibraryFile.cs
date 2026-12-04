using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.Core.Files;

/// <summary>
/// One program in a library file, with the user tones it plays (by user tone slot).
/// Programs refer to tones only by slot number, so the tones travel with the program: when it goes back
/// to the unit the editor can tell whether those slots still hold the same sounds.
/// </summary>
public sealed class LibraryProgram(ProgramData data, IReadOnlyDictionary<int, ToneData> tones)
{
    public ProgramData Data { get; } = data;
    public IReadOnlyDictionary<int, ToneData> Tones { get; } = tones;
    public string Name => Data.Name;

    /// <summary>User tone slots the 4 parts and the vocoder carrier refer to.</summary>
    public static IReadOnlyList<int> UserTonesOf(ProgramData data) =>
        data.AllParts.Select(p => p.Tone.UserToneNumber).OfType<int>().Distinct().Order().ToList();

    public LibraryProgram Clone() => new(Data.Clone(), Tones);
}

/// <summary>
/// A library of programs kept on the PC (a setlist, or the whole unit saved at once): an ordered list of any length.
/// File format (.axlib, JSON): every block as hex; tones stored once per distinct content.
/// <code>
/// { "format": "ax-edge-library", "version": 1, "name": "Koncert",
///   "programs": [ { "blocks": { "Program Common": "52616469…", … }, "tones": { "71": "3f2a…" } } ],
///   "tones": { "3f2a…": { "Tone Common": "…", … } } }
/// </code>
/// </summary>
public sealed class ProgramLibraryFile
{
    public const string Extension = ".axlib";
    private const string FormatName = "ax-edge-library";

    public string Name { get; set; } = "";
    public List<LibraryProgram> Programs { get; } = [];

    public void Save(string path)
    {
        var tones = new Dictionary<string, Dictionary<string, string>>();
        var dto = new FileDto
        {
            Format = FormatName,
            Version = 1,
            Name = Name,
            Programs = Programs.Select(p => new ProgramDto
            {
                // a stand-in stays missing, so the program never brings a made-up carrier MFX to the unit
                Blocks = p.Data.Blocks.Where(b => !p.Data.IsStandIn(b.Def.Name))
                    .ToDictionary(b => b.Def.Name, b => Convert.ToHexString(b.Data)),
                Tones = p.Tones.ToDictionary(t => t.Key.ToString(), t =>
                {
                    var blocks = t.Value.Blocks.ToDictionary(b => b.Def.Name, b => Convert.ToHexString(b.Data));
                    var key = Hash(t.Value);
                    tones.TryAdd(key, blocks);
                    return key;
                }),
            }).ToList(),
        };
        dto.Tones = tones;
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(dto, Json));
        File.Move(tmp, path, overwrite: true); // never leave a half-written library behind
    }

    public static ProgramLibraryFile Load(string path)
    {
        var dto = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(path), Json)
                  ?? throw new InvalidDataException("Empty library file.");
        if (dto.Format != FormatName) throw new InvalidDataException($"{Path.GetFileName(path)} is not an AX Edge library.");
        var tones = (dto.Tones ?? []).ToDictionary(t => t.Key, t => new ToneData(
            AxEdgeLayout.Tone.Select(def => new BlockData(def, Convert.FromHexString(t.Value[def.Name])))));
        var file = new ProgramLibraryFile { Name = dto.Name ?? Path.GetFileNameWithoutExtension(path) };
        foreach (var p in dto.Programs ?? [])
        {
            // libraries saved by older versions have no carrier MFX: it gets a stand-in that is never written
            var data = ProgramData.FromBlocks(def => p.Blocks.TryGetValue(def.Name, out var hex) ? Convert.FromHexString(hex) : null);
            var programTones = (p.Tones ?? []).ToDictionary(t => int.Parse(t.Key), t => tones[t.Value]);
            file.Programs.Add(new LibraryProgram(data, programTones));
        }
        return file;
    }

    /// <summary>Short content hash, so the same tone used by many programs is stored once.</summary>
    private static string Hash(ToneData tone)
    {
        using var sha = SHA256.Create();
        foreach (var def in AxEdgeLayout.Tone)
        {
            var data = tone.Block(def.Name).Data;
            sha.TransformBlock(data, 0, data.Length, null, 0);
        }
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!)[..16];
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed class FileDto
    {
        public string? Format { get; set; }
        public int Version { get; set; }
        public string? Name { get; set; }
        public List<ProgramDto>? Programs { get; set; }
        public Dictionary<string, Dictionary<string, string>>? Tones { get; set; }
    }

    private sealed class ProgramDto
    {
        public Dictionary<string, string> Blocks { get; set; } = [];
        public Dictionary<string, string>? Tones { get; set; }
    }
}
