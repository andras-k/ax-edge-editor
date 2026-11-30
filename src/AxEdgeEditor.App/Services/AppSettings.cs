using System;
using System.IO;
using System.Text.Json;

namespace AxEdgeEditor.App.Services;

/// <summary>Small per-user settings in %APPDATA%\AxEdgeEditor\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Key of the last connection ("Usb:AX-Edge", "Bluetooth:AX-Edge", "Virtual").</summary>
    public string? LastConnection { get; set; }

    /// <summary>UI language ("en", "cs"); null = follow Windows.</summary>
    public string? Language { get; set; }

    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AxEdgeEditor", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // settings are a convenience; never fail the app because of them
        }
    }
}
