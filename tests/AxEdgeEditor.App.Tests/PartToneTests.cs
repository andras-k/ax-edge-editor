using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Tests;

public class PartToneTests
{
    private static (PartViewModel Part, List<ToneOption> Options) Make()
    {
        var program = ProgramData.Partial([]);
        program.Parts[0].Tone = ToneRef.User(3);
        var options = Enumerable.Range(1, 10)
            .Select(n => new ToneOption(ToneRef.User(n), $"T{n:000}", "user"))
            .Append(new ToneOption(ToneRef.Preset(1), "P0001", "cat:34"))
            .ToList();
        List<ToneGroup> groups = [new("all", options.Count), new("user", 10), new("cat:34", 1, 34)];
        return (new PartViewModel(program.Parts[0], new Library { Programs = [], Tones = [] }, options, groups), options);
    }

    [Fact]
    public void Picking_a_tone_in_a_filtered_group_keeps_the_list_and_takes()
    {
        var (part, options) = Make();
        part.SelectedToneGroup = part.ToneGroups.Single(g => g.Key == "user");
        var list = part.FilteredToneOptions;

        part.SelectedTone = options[4];   // T005
        part.Refresh();                    // every edit refreshes all bindings

        Assert.Equal(ToneRef.User(5), part.Part.Tone);
        Assert.Same(list, part.FilteredToneOptions); // a new instance would reset the ComboBox mid-selection
        Assert.Equal(options[4], part.SelectedTone);
    }

    [Fact]
    public void Filtered_list_follows_a_tone_from_another_group()
    {
        var (part, _) = Make();
        part.SelectedToneGroup = part.ToneGroups.Single(g => g.Key == "user");
        Assert.DoesNotContain(part.FilteredToneOptions, o => o.Ref == ToneRef.Preset(1));

        part.Part.Tone = ToneRef.Preset(1);  // undo, revert, copy …
        part.Refresh();

        Assert.Contains(part.FilteredToneOptions, o => o.Ref == ToneRef.Preset(1));
        Assert.Equal(11, part.FilteredToneOptions.Count);
    }
}
