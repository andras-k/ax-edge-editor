using System;
using System.Linq;
using System.Reflection;
using AxEdgeEditor.Core.Updates;

namespace AxEdgeEditor.App.Services;

/// <summary>The running version (the release build gets -p:Version=x.y.z; local builds stay 1.0.0 = "development").</summary>
public static class AppVersion
{
    public static string? Informational { get; } = typeof(AppVersion).Assembly
        .GetCustomAttributes<AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0];

    /// <summary>A release version, or null for a local build (no update check then). AXEDGE_VERSION overrides it for testing.</summary>
    public static Version? Current =>
        ReleaseCheck.ParseVersion(Environment.GetEnvironmentVariable("AXEDGE_VERSION")) is { } forced ? forced
        : Informational is null or "1.0.0" ? null
        : ReleaseCheck.ParseVersion(Informational);

    public static string Label => Current is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "dev";
}
