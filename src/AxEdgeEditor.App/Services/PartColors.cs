using Avalonia.Media;

namespace AxEdgeEditor.App.Services;

/// <summary>One color per part, the same everywhere (mixer, zones, velocity, library, controllers).</summary>
public static class PartColors
{
    public static readonly Color[] Colors =
    [
        Color.Parse("#F28C38"), // part 1 – orange
        Color.Parse("#4C9DFF"), // part 2 – blue
        Color.Parse("#2FC79A"), // part 3 – teal
        Color.Parse("#B78BFF"), // part 4 – violet
        Color.Parse("#E3C04B"), // part 5 (vocoder carrier) – yellow
    ];

    public static Color For(int partNumber) => Colors[(partNumber - 1) % Colors.Length];

    public static IBrush BrushFor(int partNumber) => new SolidColorBrush(For(partNumber));
}
