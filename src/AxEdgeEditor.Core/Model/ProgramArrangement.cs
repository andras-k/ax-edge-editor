namespace AxEdgeEditor.Core.Model;

/// <summary>
/// A planned new order of the user programs: slot n will receive the program that is now in <see cref="SourceOf"/>(n).
/// Nothing touches the unit until the plan is applied; <see cref="Changes"/> lists the slots that must be written.
/// </summary>
public sealed class ProgramArrangement
{
    private readonly List<int> _sources;

    public ProgramArrangement(int count = 320) => _sources = Enumerable.Range(1, count).ToList();

    public int Count => _sources.Count;

    /// <summary>Which current slot (1-based) ends up in <paramref name="slot"/>.</summary>
    public int SourceOf(int slot) => _sources[slot - 1];

    /// <summary>Slots whose content changes, with the slot their new content comes from.</summary>
    public IReadOnlyList<(int Slot, int Source)> Changes =>
        _sources.Select((source, i) => (Slot: i + 1, Source: source)).Where(c => c.Slot != c.Source).ToList();

    public bool HasChanges => Changes.Count > 0;

    public event Action? Changed;

    /// <summary>Takes the program out of <paramref name="from"/> and inserts it at <paramref name="to"/>; the slots between shift by one.</summary>
    public void Move(int from, int to)
    {
        Check(from); Check(to);
        if (from == to) return;
        var item = _sources[from - 1];
        _sources.RemoveAt(from - 1);
        _sources.Insert(to - 1, item);
        Changed?.Invoke();
    }

    /// <summary>Exchanges two slots; nothing else moves.</summary>
    public void Swap(int a, int b)
    {
        Check(a); Check(b);
        if (a == b) return;
        (_sources[a - 1], _sources[b - 1]) = (_sources[b - 1], _sources[a - 1]);
        Changed?.Invoke();
    }

    /// <summary>Slot <paramref name="to"/> gets a copy of what <paramref name="from"/> will hold; its own program is overwritten.</summary>
    public void CopyTo(int from, int to)
    {
        Check(from); Check(to);
        if (from == to) return;
        _sources[to - 1] = _sources[from - 1];
        Changed?.Invoke();
    }

    public void Reset()
    {
        for (var i = 0; i < _sources.Count; i++) _sources[i] = i + 1;
        Changed?.Invoke();
    }

    /// <summary>Programs that disappear (no slot takes them any more) – overwritten by a copy.</summary>
    public IReadOnlyList<int> Lost => Enumerable.Range(1, Count).Except(_sources).ToList();

    private void Check(int slot) => ArgumentOutOfRangeException.ThrowIfNotEqual(slot is >= 1 && slot <= Count, true, nameof(slot));
}
