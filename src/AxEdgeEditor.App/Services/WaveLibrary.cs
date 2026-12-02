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
/// The PCM wave names of the connected unit. They are read from the AX-Edge once (Roland's names are not shipped with
/// the editor) and kept in %LOCALAPPDATA%\AxEdgeEditor\wave-list.json; when the installed expansions change, the list
/// is read again.
/// </summary>
public static class WaveLibrary
{
    /// <summary>AXEDGE_WAVES overrides it (the screenshot tool and tests use a temporary file).</summary>
    public static string FilePath =>
        Environment.GetEnvironmentVariable("AXEDGE_WAVES") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxEdgeEditor", "wave-list.json");

    private static WaveList? _current;
    private static AxEdgeSession? _checked;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The known list (from the cache file until the unit was asked); empty when there is none yet.</summary>
    public static WaveList Current => _current ??= Load() ?? WaveList.Empty;

    /// <summary>Raised (on any thread) after a new list was read from the unit.</summary>
    public static event Action<WaveList>? Changed;

    /// <summary>
    /// The list for this unit: the cached one when its expansions still match (checked once per connection),
    /// otherwise read from the unit and cached. <paramref name="force"/> always reads it again.
    /// </summary>
    public static async Task<WaveList> EnsureAsync(AxEdgeSession session, bool force = false,
        Action<int, int>? progress = null, CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        try
        {
            if (!force && _checked == session && Current.Count > 0) return Current;
            if (!force && Current.Count > 0)
            {
                var signature = await Task.Run(session.ReadExpansionSignature, ct);
                if (signature == Current.Signature)
                {
                    _checked = session;
                    return Current;
                }
                Log.Info("App", $"installed expansions changed ({Current.Signature} → {signature}); reading the wave list again");
            }
            var list = await Task.Run(() => session.ReadWaveList(progress, ct), ct);
            if (list.Count == 0) throw new TimeoutException("The AX-Edge sent no wave names.");
            _current = list;
            _checked = session;
            Save(list);
            Changed?.Invoke(list);
            return list;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Forgets the loaded list (tests, after <see cref="FilePath"/> changed).</summary>
    public static void Reset()
    {
        _current = null;
        _checked = null;
    }

    // ---------------- cache file ----------------

    private sealed record WaveDto(int N, string Name);
    private sealed record BankDto(int Type, int Id, string Label, string Description, List<WaveDto> Waves);
    private sealed record Dto(int Version, DateTime SavedAt, string Signature, List<BankDto> Banks);

    private static void Save(WaveList list)
    {
        try
        {
            var dto = new Dto(1, DateTime.Now, list.Signature, list.Banks.Select(b => new BankDto(b.GroupType, b.GroupId, b.Label,
                b.Description, b.Waves.Select(w => new WaveDto(w.Number, w.Name)).ToList())).ToList());
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(dto));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"saving the wave list failed: {ex.Message}");
        }
    }

    private static WaveList? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var dto = JsonSerializer.Deserialize<Dto>(File.ReadAllText(FilePath));
            if (dto is null || dto.Version != 1) return null;
            return new WaveList(dto.Banks.Select(b => new WaveBank(b.Type, b.Id, b.Label, b.Description,
                b.Waves.Select(w => new WaveEntry(w.N, w.Name)).ToList())).ToList(), dto.Signature);
        }
        catch (Exception ex)
        {
            Log.Warn("App", $"reading the wave list cache failed: {ex.Message}");
            return null;
        }
    }
}
