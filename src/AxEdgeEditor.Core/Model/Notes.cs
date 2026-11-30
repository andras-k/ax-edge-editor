namespace AxEdgeEditor.Core.Model;

/// <summary>MIDI note names as Roland uses them: 60 = C4, 0 = C-1, 127 = G9.</summary>
public static class Notes
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public static string Name(int note) => $"{Names[note % 12]}{note / 12 - 1}";

    public static bool IsBlack(int note) => (note % 12) is 1 or 3 or 6 or 8 or 10;

    /// <summary>Parses "C4", "c#4", "Db-1", "60".</summary>
    public static bool TryParse(string? text, out int note)
    {
        note = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (int.TryParse(text, out note)) return note is >= 0 and <= 127;

        var letter = char.ToUpperInvariant(text[0]);
        var baseIndex = Array.IndexOf(Names, letter.ToString());
        if (baseIndex < 0) return false;

        var i = 1;
        if (i < text.Length && text[i] == '#') { baseIndex++; i++; }
        else if (i < text.Length && (text[i] == 'b' || text[i] == 'B') && i + 1 < text.Length) { baseIndex--; i++; }

        if (!int.TryParse(text[i..], out var octave)) return false;
        note = (octave + 1) * 12 + baseIndex;
        return note is >= 0 and <= 127;
    }
}
