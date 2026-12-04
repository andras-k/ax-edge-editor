using System;
using System.Runtime.InteropServices;

namespace AxEdgeEditor.App.Services;

/// <summary>
/// "Report a problem": a new GitHub issue with a short form and the facts that help to reproduce it (editor version,
/// operating system, unit firmware and connection). Nothing personal goes into the link: no names, no paths with the
/// user name, no log content – the reporter attaches the log themselves.
/// </summary>
public static class BugReport
{
    public static string NewIssueUrl(string unit) => $"{Links.Issues}/new?body={Uri.EscapeDataString(Body(unit))}";

    /// <param name="unit">What the editor is connected to, e.g. "AX-Edge fw 1.01 via Bluetooth".</param>
    public static string Body(string unit) =>
        $"""
        **What happened?**


        **What did you expect instead?**


        **Steps to reproduce**
        1. 

        ---
        AX Edge Editor {AppVersion.Label} · {OperatingSystemLabel} · {unit}

        If you can, attach today's log (`editor-YYYYMMDD.log`) from {LogFolderHint}.
        """;

    public static string OperatingSystemLabel =>
        $"{(OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux")} " +
        $"{Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})";

    /// <summary>Where the logs are, written without the user's name.</summary>
    public static string LogFolderHint => OperatingSystem.IsWindows()
        ? @"`%LOCALAPPDATA%\AxEdgeEditor\logs`"
        : OperatingSystem.IsMacOS()
            ? "`~/Library/Application Support/AxEdgeEditor/logs`"
            : "`~/.local/share/AxEdgeEditor/logs`";
}
