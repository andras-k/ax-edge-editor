using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;
using AxEdgeEditor.Core.Protocol;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// The last known library of the real unit (%LOCALAPPDATA%\AxEdgeEditor\library-cache.json), so the editor starts
/// at once and only refreshes it in the background. Complete programs are stored whole; programs known only from
/// the library summary keep just those blocks.
/// </summary>
public static class LibraryCache
{
    /// <summary>AXEDGE_CACHE overrides it (the screenshot tool uses a temporary file).</summary>
    public static string FilePath =>
        Environment.GetEnvironmentVariable("AXEDGE_CACHE") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "library-cache.json");

    private sealed class Dto
    {
        public int Version { get; set; } = 1;
        public DateTime SavedAt { get; set; }
        public string? Source { get; set; }
        public List<ProgramDto> Programs { get; set; } = [];
        public List<ToneDto> Tones { get; set; } = [];
    }

    private sealed class ProgramDto
    {
        public int N { get; set; }
        public bool Complete { get; set; }
        public Dictionary<string, string> Blocks { get; set; } = [];
    }

    private sealed record ToneDto(int N, string Name, int Cat);

    public static void Save(Library library)
    {
        try
        {
            var dto = new Dto
            {
                SavedAt = DateTime.Now,
                Source = library.Source,
                Programs = library.Programs.Select(p => new ProgramDto
                {
                    N = p.Number,
                    Complete = p.IsComplete,
                    Blocks = p.Data.Blocks
                        .Where(b => p.IsComplete || AxEdgeLayout.ProgramSummaryBlocks.Contains(b.Def.Name))
                        .ToDictionary(b => b.Def.Name, b => Convert.ToHexString(b.Data)),
                }).ToList(),
                Tones = library.Tones.Select(t => new ToneDto(t.Number, t.Name, t.Category)).ToList(),
            };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dto));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"saving the library cache failed: {ex.Message}");
        }
    }

    public static Library? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(FilePath));
            if (dto is null || dto.Programs.Count != AxEdgeMap.UserProgramCount) return null;
            var programs = dto.Programs.OrderBy(p => p.N).Select(p => new ProgramSlot(p.N,
                ProgramData.Partial(AxEdgeLayout.Program
                    .Where(def => p.Blocks.ContainsKey(def.Name))
                    .Select(def => new BlockData(def, Convert.FromHexString(p.Blocks[def.Name])))),
                // a cache from an older version lacks blocks added since (the carrier MFX): read the program again
                p.Complete && AxEdgeLayout.Program.All(def => p.Blocks.ContainsKey(def.Name)))).ToList();
            var tones = dto.Tones.OrderBy(t => t.N).Select(t => new ToneInfo(t.N, t.Name, t.Cat)).ToList();
            Log.Info("App", $"library from cache ({dto.SavedAt:g})");
            return new Library { Programs = programs, Tones = tones, Source = dto.Source ?? "cache" };
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"library cache unreadable, ignored: {ex.Message}");
            return null;
        }
    }
}
