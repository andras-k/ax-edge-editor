using Avalonia.Controls;
using AxEdgeEditor.App.ViewModels;

namespace AxEdgeEditor.App.Views;

/// <summary>"Save / Discard / Stay" before unsaved edits would be lost.</summary>
public partial class UnsavedChangesDialog : Window
{
    public UnsavedChangesDialog() : this(new UnsavedPrompt("", true)) { }

    public UnsavedChangesDialog(UnsavedPrompt prompt)
    {
        InitializeComponent();
        MessageText.Text = prompt.Message;
        SaveButton.IsVisible = prompt.CanSave;
        if (!prompt.CanSave) DiscardButton.Classes.Add("primary");
        SaveButton.Click += (_, _) => Close(UnsavedChoice.Save);
        DiscardButton.Click += (_, _) => Close(UnsavedChoice.Discard);
        StayButton.Click += (_, _) => Close(UnsavedChoice.Stay);
    }
}
