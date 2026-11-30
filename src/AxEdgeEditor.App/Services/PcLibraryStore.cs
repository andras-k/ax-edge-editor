using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AxEdgeEditor.Core.Backup;
using AxEdgeEditor.Core.Files;

namespace AxEdgeEditor.App.Services;

/// <summary>Program libraries kept on the PC (.axlib files) in Documents\AX Edge Editor\Libraries.</summary>
public static class PcLibraryStore
{
    /// <summary>AXEDGE_LIBRARIES overrides it (the screenshot tool uses a temporary folder).</summary>
    public static string Folder =>
        Environment.GetEnvironmentVariable("AXEDGE_LIBRARIES") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AX Edge Editor", "Libraries");

    public sealed record Entry(string Path, string Name, int Count, DateTime Modified);

    public static List<Entry> List()
    {
        var list = new List<Entry>();
        if (!Directory.Exists(Folder)) return list;
        foreach (var file in Directory.EnumerateFiles(Folder, "*" + ProgramLibraryFile.Extension))
        {
            try
            {
                var lib = ProgramLibraryFile.Load(file);
                list.Add(new Entry(file, lib.Name, lib.Programs.Count, File.GetLastWriteTime(file)));
            }
            catch (Exception)
            {
                // not a library we can read: not offered
            }
        }
        return list.OrderByDescending(e => e.Modified).ToList();
    }

    /// <summary>A free file name in the library folder for <paramref name="name"/>.</summary>
    public static string NewPath(string name)
    {
        Directory.CreateDirectory(Folder);
        var stem = BackupWriter.SafeFileName(name);
        var path = Path.Combine(Folder, stem + ProgramLibraryFile.Extension);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(Folder, $"{stem} ({i}){ProgramLibraryFile.Extension}");
        return path;
    }

    public static string Create(string name)
    {
        var path = NewPath(name);
        new ProgramLibraryFile { Name = name }.Save(path);
        return path;
    }

    /// <summary>Copies a library from elsewhere into the folder (checks that it can be read first).</summary>
    public static string Import(string source)
    {
        var lib = ProgramLibraryFile.Load(source);
        var path = NewPath(lib.Name.Length > 0 ? lib.Name : Path.GetFileNameWithoutExtension(source));
        File.Copy(source, path);
        return path;
    }
}
