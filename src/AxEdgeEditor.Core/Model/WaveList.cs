namespace AxEdgeEditor.Core.Model;

/// <summary>One PCM wave as a tone refers to it: <see cref="Number"/> is the value of WAVE L/R (1-based, 0 = off).</summary>
public sealed record WaveEntry(int Number, string Name)
{
    public string Category { get; } = WaveCategories.Guess(Name);
    public string NumberLabel => $"{Number:0000}";
}

/// <summary>
/// A wave bank: the internal INT-A/B/C or an installed expansion. <see cref="GroupType"/> and <see cref="GroupId"/>
/// are the values of WAVE GROUP and WAVE GROUP ID in a tone partial (INT 10/8/11, expansion EXZ009 = EXP 1009).
/// </summary>
public sealed record WaveBank(int GroupType, int GroupId, string Label, string Description, IReadOnlyList<WaveEntry> Waves)
{
    public const int Internal = 0;
    public const int Expansion = 1;

    public string Key => KeyOf(GroupType, GroupId);
    public static string KeyOf(int groupType, int groupId) => $"{groupType}:{groupId}";

    public WaveEntry? Find(int number) => number >= 1 && number <= Waves.Count && Waves[number - 1].Number == number
        ? Waves[number - 1]
        : Waves.FirstOrDefault(w => w.Number == number);

    /// <summary>Label for a bank the unit doesn't have (an expansion that isn't installed): "EXZ007".</summary>
    public static string FallbackLabel(int groupType, int groupId) => groupType switch
    {
        Internal => groupId switch { 10 => "INT-A", 8 => "INT-B", 11 => "INT-C", _ => $"INT {groupId}" },
        Expansion when groupId >= 1000 => $"EXZ{groupId - 1000:000}",
        Expansion => $"EXP {groupId}",
        _ => $"{groupType}:{groupId}",
    };
}

/// <summary>
/// The PCM waves the unit has, read with <see cref="Device.AxEdgeSession.ReadWaveList"/> and cached by the app.
/// <see cref="Signature"/> names the installed expansions, so a changed set can be noticed cheaply.
/// </summary>
public sealed class WaveList(IReadOnlyList<WaveBank> banks, string signature)
{
    public IReadOnlyList<WaveBank> Banks { get; } = banks;
    public string Signature { get; } = signature;
    public int Count => Banks.Sum(b => b.Waves.Count);

    public WaveBank? Bank(int groupType, int groupId) =>
        Banks.FirstOrDefault(b => b.GroupType == groupType && b.GroupId == groupId);

    public WaveEntry? Find(int groupType, int groupId, int number) => Bank(groupType, groupId)?.Find(number);

    /// <summary>"MG Saw 1", "OFF" for 0, or "EXZ007 #12" when the bank or the wave is unknown.</summary>
    public string Describe(int groupType, int groupId, int number)
    {
        if (number == 0) return "OFF";
        if (Find(groupType, groupId, number) is { } wave) return wave.Name;
        var bank = Bank(groupType, groupId)?.Label ?? WaveBank.FallbackLabel(groupType, groupId);
        return $"{bank} #{number}";
    }

    public static WaveList Empty { get; } = new([], "");
}

/// <summary>
/// Categories for the wave browser. The unit sends only names, so the category is guessed from the name
/// (first matching rule wins; drums before instruments, so "808 Cowbell" is a drum, not a bell).
/// </summary>
public static class WaveCategories
{
    public const string Drums = "Drums & Perc";
    public const string Piano = "Piano";
    public const string EPiano = "E.Piano";
    public const string Keys = "Keys & Mallets";
    public const string Organ = "Organ";
    public const string Guitar = "Guitar";
    public const string Bass = "Bass";
    public const string Strings = "Strings";
    public const string Brass = "Brass";
    public const string Wind = "Wind";
    public const string Voice = "Voice & Choir";
    public const string Synth = "Synth";
    public const string Noise = "Noise & FX";
    public const string Other = "Other";

    public static IReadOnlyList<string> All { get; } =
        [Synth, Piano, EPiano, Keys, Organ, Guitar, Bass, Strings, Brass, Wind, Voice, Drums, Noise, Other];

    // "Word$" = a whole word ("Cla$" is a clap, not "Clav"); anything else = part of the name. Case-sensitive.
    private static readonly (string Category, string[] Words)[] Rules =
    [
        (Noise, ["Nz", "Noise", "REV ", "Hit", "Laser", "Zap", "Gun", "Car$", "Door", "Dog", "Bird", "Applause", "Laugh",
            "Helicopter", "Airplane", "Footstep", "Heartbeat", "River", "Monsoon", "Bubble", "Phone", "Scratch", "Wind",
            "Click", "Metronome", "Metro", "Engine", "Particles", "Machine", "Thunder", "Sea$", "Gallop", "Siren", "Train",
            "Space", "Scream", "Yeah", "Wooh", "Baby", "Swish", "Switch", "Wood Crak", "Scrape", "Rad Hose", "Thrill"]),
        (Drums, ["Kick", "Snr", "Snare", "Sn1", "Sn2", "Sn3", "HiHat", "HH", "Cym", "Crash", "Ride", "China", "Splash",
            "Tom", "To$", "Clap", "Cla$", "Rim", "Cowbell", "Conga", "Cnga", "CngP", "Cga", "Bongo", "Timbal", "Agogo",
            "Cabasa", "Maracas", "Mrct", "Shaker", "Tamb", "Guiro", "Claves", "Cuica", "Whistle", "Triangle", "Castanet",
            "Quijada", "Belltree", "Brush", "Stick", "Flm", "Roll", "Drum", "Dru$", "Timpani", "BD", "SN$", "Block",
            "StrChime", "Concert S", "Rattles", "Cu$", "Cup$", "Kck", "RVB", "CStk", "Stk", "OpH", "Rd Edge", "Snap", "Slap$",
            "Vibraslap", "MetalBt", "Tabla", "Udu", "Surdo", "Hi Q", "SN$", "Punch", "HseHt"]),
        (Voice, ["Vox", "VOX", "Voice", "Choir", "Chr$", "Aah", "Ahh", "Ooh", "Eeh", "Iih", "Formant", "Doo", "Hah$", "Hu$",
            "Female", "Male", "Dipthong", "MMM", "Hum$"]),
        (EPiano, ["E.Pno", "E.Piano", "EP", "Rhodes", "Wurl", "MK-80"]),
        (Piano, ["Piano", "Pno", "Grand", "MKS-20"]),
        (Organ, ["Organ", "Org", "B3", "Rtry", "Accord", "Musette"]),
        (Drums, ["Perc"]),
        (Keys, ["Clav", "Harpsi", "Celesta", "Glocken", "Vibe", "Vibra", "Marimba", "Xylo", "Kalimba", "Music Box", "Bell",
            "Chime", "Mallet", "Dulcimer", "Koto", "Santur", "Yangqin", "Shami", "Taishokoto", "Gamelan", "Anklung", "Crystal", "Plink", "Icy Keys", "Steel"]),
        (Bass, ["Bass", "Bs", "Contrabass", "Fretless", "Cb$", "EB$", "Slap", "Sousaphone"]),
        (Guitar, ["Gtr", "Guitar", "Gt", "Banjo", "Sitar", "Harp", "Pick", "Nylon", "Mute Dist", "PowerChord", "Overdrive",
            "Distortion", "Bad Axe", "Pluck", "Muters", "Mute T"]),
        (Strings, ["Str", "Violin", "Vln", "Viola", "Vla$", "Vn$", "Va$", "Spcct", "Trem$", "STR", "Cello", "Vc$", "Pizz", "Pz$", "Stc$", "Orch", "OrcUnison"]),
        (Brass, ["Brass", "Brs", "Tp$", "Tpt", "French$", "Trumpet", "Tb$", "Trombone", "Horn", "Flugel", "Tuba", "HarmonMute"]),
        (Wind, ["Sax", "Flute", "Piccolo", "Clarinet", "Oboe", "Bassoon", "Recorder", "Pan$", "PanPipe", "Pipe", "Ocarina",
            "Bagpipe", "Harmonica", "G-harp", "Shannai", "Shaku", "Shakuhachi", "Blow", "Breath"]),
        (Synth, ["Saw", "Sqr", "Square", "Pulse", "Pls", "PWM", "Tri", "Sin", "Ramp", "Wave", "Wv", "Lead", "Ld$", "Pad",
            "Synth", "Syn", "JP", "JX", "Juno", "MG", "SH-", "MC", "D-50", "JD", "LA-", "FM", "CS80", "TB", "Poly", "Sync",
            "Digi", "DIGI", "Mod", "Jupiter", "Stack", "Spectrum", "Atmosph", "Pulsatron", "Cosine", "Vibwave",
            "Cutters", "Fireflies", "Revalation", "lead", "Buzz"]),
    ];

    private static readonly char[] Separators = [' ', '.', '&', '-', '+', '\'', '/', '(', ')'];

    public static string Guess(string name)
    {
        var words = name.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        foreach (var (category, patterns) in Rules)
            foreach (var pattern in patterns)
                if (pattern.EndsWith('$') ? words.Contains(pattern[..^1]) : name.Contains(pattern, StringComparison.Ordinal))
                    return category;
        return Other;
    }
}
