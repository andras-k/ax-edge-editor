using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Tests;

public class PartToneEditTests
{
    private static Library SampleLibrary() => new()
    {
        Programs = [],
        Tones = [new(1, "Big Lead", 34), new(2, "Warm Pad", 36)],
        PresetTones = [new(1, "AX Classic Lead", 34)],
    };

    [Fact]
    public void A_part_with_a_user_tone_opens_it_in_the_tone_editor()
    {
        var library = SampleLibrary();
        var program = ProgramData.Partial([]);
        program.Parts[0].Tone = ToneRef.User(2);
        program.Parts[1].Tone = ToneRef.Preset(1);
        var editor = new ProgramEditorViewModel(1, program, library, session: null);
        var opened = new List<int>();
        editor.EditTone = opened.Add;

        var user = editor.Parts[0];
        Assert.True(user.ShowEditTone);
        Assert.False(user.ShowPresetHint);
        user.EditToneCommand.Execute(null);
        Assert.Equal([2], opened);

        // a preset tone can't be edited: no button, a hint instead
        var preset = editor.Parts[1];
        Assert.False(preset.ShowEditTone);
        Assert.True(preset.ShowPresetHint);
        preset.EditToneCommand.Execute(null);
        Assert.Equal([2], opened);

        // choosing a user tone for it shows the button
        var changed = new List<string?>();
        preset.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        preset.Tone = ToneRef.User(1);
        Assert.True(preset.ShowEditTone);
        Assert.Contains(changed, n => string.IsNullOrEmpty(n) || n == nameof(PartViewModel.ShowEditTone));
    }

    [Fact]
    public void Parts_refresh_the_tone_name_after_the_tone_was_saved()
    {
        var library = SampleLibrary();
        var program = ProgramData.Partial([]);
        program.Parts[0].Tone = ToneRef.User(2);
        var editor = new ProgramEditorViewModel(1, program, library, session: null);
        Assert.Contains("Warm Pad", editor.Parts[0].ToneName);

        library.Tones = [library.Tones[0], library.Tones[1] with { Name = "Glass Pad" }];
        var changed = false;
        editor.Parts[0].PropertyChanged += (_, _) => changed = true;
        editor.RefreshToneNames();
        Assert.True(changed);
        Assert.Contains("Glass Pad", editor.Parts[0].ToneName);
    }

    [Fact]
    public void Without_a_tone_editor_there_is_no_button()
    {
        var part = new PartViewModel(ProgramData.Partial([]).Parts[0], SampleLibrary());
        Assert.False(part.ShowEditTone);
        Assert.False(part.ShowPresetHint);
    }
}
