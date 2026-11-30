using AxEdgeEditor.Core.Files;

namespace AxEdgeEditor.Core.Model;

/// <summary>
/// What a slot will hold after the plan is written: either the program now in another slot of the unit
/// (<see cref="FromSlot"/>), or a program brought in from outside – a PC library or a backup (<see cref="External"/>).
/// </summary>
public sealed record ArrangementEntry
{
    /// <summary>The slot whose current program goes here; null for an external program.</summary>
    public int? FromSlot { get; init; }

    public LibraryProgram? External { get; init; }

    /// <summary>Where an external program comes from, for the UI ("Koncert Lucerna 2026 · 8").</summary>
    public string? Origin { get; init; }

    public static ArrangementEntry Slot(int slot) => new() { FromSlot = slot };

    public static ArrangementEntry From(LibraryProgram program, string origin) =>
        new() { External = program, Origin = origin };
}

/// <summary>
/// A planned new content of the user program slots. Nothing touches the unit until the plan is applied;
/// <see cref="Changes"/> lists the slots that must be written.
/// </summary>
public sealed class ProgramArrangement
{
    private readonly List<ArrangementEntry> _entries;

    public ProgramArrangement(int count = 320) =>
        _entries = Enumerable.Range(1, count).Select(ArrangementEntry.Slot).ToList();

    public int Count => _entries.Count;

    public ArrangementEntry EntryAt(int slot) => _entries[slot - 1];

    /// <summary>Which current slot ends up in <paramref name="slot"/>; 0 for an external program.</summary>
    public int SourceOf(int slot) => _entries[slot - 1].FromSlot ?? 0;

    public bool IsChanged(int slot) => _entries[slot - 1].FromSlot != slot;

    /// <summary>Slots whose content changes, with what goes there.</summary>
    public IReadOnlyList<(int Slot, ArrangementEntry Entry)> Changes =>
        _entries.Select((e, i) => (Slot: i + 1, Entry: e)).Where(c => c.Entry.FromSlot != c.Slot).ToList();

    public bool HasChanges => _entries.Select((e, i) => e.FromSlot != i + 1).Any(x => x);

    /// <summary>Current programs that no slot keeps any more (overwritten).</summary>
    public IReadOnlyList<int> Lost =>
        Enumerable.Range(1, Count).Except(_entries.Select(e => e.FromSlot).OfType<int>()).ToList();

    /// <summary>Takes the content of <paramref name="from"/> out and inserts it at <paramref name="to"/>; the slots between shift by one.</summary>
    public void Move(int from, int to)
    {
        Check(from); Check(to);
        if (from == to) return;
        var item = _entries[from - 1];
        _entries.RemoveAt(from - 1);
        _entries.Insert(to - 1, item);
    }

    /// <summary>Exchanges two slots; nothing else moves.</summary>
    public void Swap(int a, int b)
    {
        Check(a); Check(b);
        if (a == b) return;
        (_entries[a - 1], _entries[b - 1]) = (_entries[b - 1], _entries[a - 1]);
    }

    /// <summary>Slot <paramref name="to"/> gets a copy of what <paramref name="from"/> will hold; its own content is overwritten.</summary>
    public void CopyTo(int from, int to)
    {
        Check(from); Check(to);
        if (from == to) return;
        _entries[to - 1] = _entries[from - 1];
    }

    /// <summary>Puts <paramref name="entry"/> into <paramref name="slot"/>, overwriting what was planned there.</summary>
    public void Replace(int slot, ArrangementEntry entry)
    {
        Check(slot);
        _entries[slot - 1] = entry;
    }

    /// <summary>
    /// Inserts <paramref name="entry"/> at <paramref name="slot"/>; the slots below shift down by one until the first one
    /// that <paramref name="isEmpty"/> says holds nothing worth keeping (an INIT program), which is used up. With no empty
    /// slot below, everything down to the last slot shifts and the last slot's program drops out (see <see cref="Lost"/>).
    /// Returns the slot whose planned content was pushed out.
    /// </summary>
    public int Insert(int slot, ArrangementEntry entry, Func<ArrangementEntry, bool> isEmpty)
    {
        Check(slot);
        var gap = FindEmptyFrom(slot, isEmpty) ?? Count;
        _entries.RemoveAt(gap - 1);
        _entries.Insert(slot - 1, entry);
        return gap;
    }

    /// <summary>The first slot from <paramref name="slot"/> down whose planned content is empty; null if none.</summary>
    public int? FindEmptyFrom(int slot, Func<ArrangementEntry, bool> isEmpty)
    {
        for (var i = slot - 1; i < _entries.Count; i++)
            if (isEmpty(_entries[i])) return i + 1;
        return null;
    }

    public void Reset()
    {
        for (var i = 0; i < _entries.Count; i++) _entries[i] = ArrangementEntry.Slot(i + 1);
    }

    private void Check(int slot) => ArgumentOutOfRangeException.ThrowIfNotEqual(slot >= 1 && slot <= Count, true, nameof(slot));
}
