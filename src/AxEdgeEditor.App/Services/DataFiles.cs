using System;
using System.Collections.Generic;
using System.IO;
using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// The data the app ships with – effects.json and preset-tones.json – built into the exe. A file of the same name
/// next to the app (or in the repository's docs folder when run from source) is used instead, so the data can be
/// replaced without a new build, e.g. after reading the presets of another firmware.
/// </summary>
public static class DataFiles
{
    public static EffectCatalog EffectCatalog() =>
        Read("effects.json") is { } json ? Core.Model.EffectCatalog.Parse(json) : Core.Model.EffectCatalog.Empty;

    public static List<ToneInfo> PresetTones() =>
        Read("preset-tones.json") is { } json ? Core.Model.PresetTones.Parse(json) : [];

    private static string? Read(string name)
    {
        try
        {
            if (BackupLocator.FindDataFile(name) is { } path)
            {
                Log.Info("App", $"{name}: file {path}");
                return File.ReadAllText(path);
            }
            using var stream = typeof(DataFiles).Assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                Log.Warn("App", $"{name}: not found");
                return null;
            }
            Log.Info("App", $"{name}: built into the app");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            Log.Error("App", $"reading {name} failed", ex);
            return null;
        }
    }
}
