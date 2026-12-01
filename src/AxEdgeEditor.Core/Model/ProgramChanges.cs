namespace AxEdgeEditor.Core.Model;

/// <summary>
/// One parameter of a program block, for the list of unsaved changes: where its bytes are, which section of the editor
/// it belongs to, and how its value reads. <see cref="Label"/> gets the block before and after the change and may return
/// null for bytes that belong to the parameter's block but are not worth listing (e.g. effect parameters the effect type
/// doesn't use) – those count as explained, not as "other data".
/// </summary>
public sealed record ParameterField(
    string Block,
    int Offset,
    int Length,
    string Section,
    Func<BlockData, BlockData, string?> Label,
    Func<BlockData, string> Format)
{
    /// <summary>A parameter with a fixed name, read as one byte or as <paramref name="length"/> nibbles.</summary>
    public static ParameterField Value(string block, int offset, string section, string label, Func<int, string> format, int length = 1) =>
        new(block, offset, length, section, (_, _) => label,
            b => format(length == 1 ? b.Get(offset) : b.GetNibbles(offset, length)));
}

/// <summary>One line of the change list. <see cref="From"/> / <see cref="To"/> are null for "other data" lines.</summary>
public sealed record ParameterChange(string Section, string Label, string? From, string? To);

public static class ProgramChanges
{
    /// <summary>
    /// The parameters that differ between <paramref name="saved"/> and <paramref name="edited"/>, in the order of
    /// <paramref name="fields"/>. Changed bytes no field explains are listed once per block (<paramref name="otherLabel"/>
    /// gets their count), so the list is empty exactly when the programs are byte for byte the same.
    /// </summary>
    public static List<ParameterChange> Compare(ProgramData saved, ProgramData edited, IReadOnlyList<ParameterField> fields,
        Func<int, string> otherLabel)
    {
        var changed = new Dictionary<string, bool[]>();
        foreach (var block in edited.Blocks)
        {
            var a = saved.Block(block.Def.Name).Data;
            var b = block.Data;
            bool[]? diff = null;
            for (var i = 0; i < b.Length; i++)
                if (a[i] != b[i]) (diff ??= new bool[b.Length])[i] = true;
            if (diff is not null) changed[block.Def.Name] = diff;
        }

        var result = new List<ParameterChange>();
        if (changed.Count == 0) return result;

        var sections = new Dictionary<string, string>();
        foreach (var field in fields)
        {
            sections.TryAdd(field.Block, field.Section);
            if (!changed.TryGetValue(field.Block, out var diff)) continue;
            var end = Math.Min(field.Offset + field.Length, diff.Length);
            var any = false;
            for (var i = field.Offset; i < end; i++) any |= diff[i];
            if (!any) continue;

            var before = saved.Block(field.Block);
            var after = edited.Block(field.Block);
            var label = field.Label(before, after);
            if (label is not null)
            {
                var from = field.Format(before);
                var to = field.Format(after);
                if (from == to) continue; // reads the same: left to "other data" so nothing goes unnoticed
                result.Add(new ParameterChange(field.Section, label, from, to));
            }
            for (var i = field.Offset; i < end; i++) diff[i] = false; // explained
        }

        foreach (var block in edited.Blocks)
        {
            if (!changed.TryGetValue(block.Def.Name, out var diff)) continue;
            var left = diff.Count(d => d);
            if (left > 0)
                result.Add(new ParameterChange(sections.GetValueOrDefault(block.Def.Name, block.Def.Name), otherLabel(left), null, null));
        }
        return result;
    }
}
