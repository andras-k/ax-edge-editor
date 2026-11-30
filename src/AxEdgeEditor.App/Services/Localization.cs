using System;
using System.Collections.Generic;
using System.Globalization;
using AxEdgeEditor.App.Resources;

namespace AxEdgeEditor.App.Services;

/// <summary>UI language. Texts live in Resources/Strings.resx (English) and Strings.cs.resx (Czech).</summary>
public static class Localization
{
    public sealed record Language(string Code, string Name)
    {
        public override string ToString() => Name;
    }

    /// <summary>Each language under its own name, so it can be found whatever the current language is.</summary>
    public static IReadOnlyList<Language> Languages { get; } = [new("en", "English"), new("cs", "Čeština")];

    public static string Current { get; private set; } = "en";

    /// <summary>Saved choice, else the Windows UI language (Czech for cs, English otherwise).</summary>
    public static string DefaultFor(string? saved) =>
        saved is "en" or "cs" ? saved
        : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs" ? "cs" : "en";

    public static void Apply(string code)
    {
        var culture = CultureInfo.GetCultureInfo(code);
        Current = code;
        Strings.Culture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    public static string Format(string format, params object?[] args) => string.Format(Strings.Culture, format, args);
}
