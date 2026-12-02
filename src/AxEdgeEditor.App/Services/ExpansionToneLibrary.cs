using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AxEdgeEditor.Core.Device;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// The tones of the expansions installed in the connected unit. They are read from the AX-Edge (Roland's names are not
/// shipped with the editor) and kept in %LOCALAPPDATA%\AxEdgeEditor\expansion-tones.json; when the installed
/// expansions change, the list is read again. The virtual unit's made-up list never touches the cache.
/// </summary>
public static class ExpansionToneLibrary
{
    /// <summary>AXEDGE_EXPANSION_TONES overrides it (the screenshot tool and tests use a temporary file).</summary>
    public static string FilePath =>
        Environment.GetEnvironmentVariable("AXEDGE_EXPANSION_TONES") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "expansion-tones.json");

    private static ExpansionToneList? _cached;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The list read from the real unit last time (from the cache file); empty when there is none yet.</summary>
    public static ExpansionToneList Cached => _cached ??= Load() ?? ExpansionToneList.Empty;

    /// <summary>
    /// The list for this unit. The real unit: the cached one when its expansions still match, otherwise read and cached.
    /// The virtual unit: always read (it is quick), never cached. <paramref name="force"/> always reads it again.
    /// </summary>
    public static async Task<ExpansionToneList> EnsureAsync(AxEdgeSession session, bool force = false,
        Action<int, int>? progress = null, CancellationToken ct = default)
    {
        if (session.IsVirtual) return await Task.Run(() => session.ReadExpansionTones(progress, ct), ct);

        await Gate.WaitAsync(ct);
        try
        {
            var signature = await Task.Run(session.ReadExpansionSignature, ct);
            if (!force && signature == Cached.Signature && (Cached.Count > 0 || signature.Length == 0)) return Cached;
            if (signature.Length == 0)
            {
                // no expansions installed: nothing to read
                var none = new ExpansionToneList([], "");
                _cached = none;
                Save(none);
                return none;
            }
            Log.Info("App", $"expansion tones: reading ({Cached.Signature} → {signature})");
            var list = await Task.Run(() => session.ReadExpansionTones(progress, ct), ct);
            if (list.Count == 0) throw new TimeoutException("The AX-Edge sent no expansion tones.");
            _cached = list;
            Save(list);
            return list;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Forgets the loaded list (tests, after <see cref="FilePath"/> changed).</summary>
    public static void Reset() => _cached = null;

    // ---------------- cache file ----------------

    private sealed record ToneDto(int N, int Msb, int Lsb, int Pc, string Name, int Cat);
    private sealed record BankDto(string Id, string ShortName, string LongName, List<ToneDto> Tones);
    private sealed record Dto(int Version, DateTime SavedAt, string Signature, List<BankDto> Banks);

    private static void Save(ExpansionToneList list)
    {
        try
        {
            var dto = new Dto(1, DateTime.Now, list.Signature, list.Banks.Select(b => new BankDto(b.Id, b.ShortName, b.LongName,
                b.Tones.Select(t => new ToneDto(t.Number, t.Tone.Msb, t.Tone.Lsb, t.Tone.Pc, t.Name, t.Category)).ToList())).ToList());
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dto));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"saving the expansion tones failed: {ex.Message}");
        }
    }

    private static ExpansionToneList? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(FilePath));
            if (dto is null || dto.Version != 1) return null;
            return new ExpansionToneList(dto.Banks.Select(b => new ExpansionToneBank(b.Id, b.ShortName, b.LongName,
                b.Tones.Select(t => new ExpansionTone(t.N, new ToneRef(t.Msb, t.Lsb, t.Pc), t.Name, t.Cat)).ToList())).ToList(), dto.Signature);
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"reading the expansion tones cache failed: {ex.Message}");
            return null;
        }
    }
}
