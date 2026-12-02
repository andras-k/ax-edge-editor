namespace AxEdgeEditor.Core.Model;

/// <summary>A tone of an installed expansion (EXZ): its place in the bank (1-based), how a part selects it, its name.</summary>
public sealed record ExpansionTone(int Number, ToneRef Tone, string Name, int Category);

/// <summary>The tones of one installed expansion, as the unit lists them.</summary>
public sealed record ExpansionToneBank(string Id, string ShortName, string LongName, IReadOnlyList<ExpansionTone> Tones)
{
    /// <summary>"Symphonique Strings" (or the short name, or the ID).</summary>
    public string Title => LongName.Length > 0 ? LongName : ShortName.Length > 0 ? ShortName : Id;
}

/// <summary>
/// The tones of the installed expansions, read with <see cref="Device.AxEdgeSession.ReadExpansionTones"/> and cached by
/// the app. <see cref="Signature"/> names the installed expansions, like <see cref="WaveList.Signature"/>.
/// </summary>
public sealed class ExpansionToneList
{
    private readonly Dictionary<ToneRef, (ExpansionToneBank Bank, ExpansionTone Tone)> _byRef = [];

    public ExpansionToneList(IReadOnlyList<ExpansionToneBank> banks, string signature)
    {
        Banks = banks;
        Signature = signature;
        foreach (var bank in banks)
            foreach (var tone in bank.Tones)
                _byRef.TryAdd(tone.Tone, (bank, tone));
    }

    public IReadOnlyList<ExpansionToneBank> Banks { get; }
    public string Signature { get; }
    public int Count => _byRef.Count;

    /// <summary>The expansion and tone a part's Bank Select/Program Change points at; null when it isn't one.</summary>
    public (ExpansionToneBank Bank, ExpansionTone Tone)? Find(ToneRef tone) =>
        _byRef.TryGetValue(tone, out var hit) ? hit : null;

    public static ExpansionToneList Empty { get; } = new([], "");
}
