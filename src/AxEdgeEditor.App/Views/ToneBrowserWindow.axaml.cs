using Avalonia.Controls;
using Avalonia.Input;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Views;

/// <summary>Picks a tone for a part. Closes with the chosen <see cref="ToneRef"/>, or null when cancelled.</summary>
public partial class ToneBrowserWindow : Window
{
    public ToneBrowserWindow() => InitializeComponent();

    public ToneBrowserWindow(ToneBrowserViewModel vm) : this()
    {
        DataContext = vm;
        OkButton.Click += (_, _) => Accept();
        CancelButton.Click += (_, _) => Close(null);
        ToneList.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control { DataContext: ToneEntry }) Accept();
        };
        // arrow keys in the search box move through the list, so typing + ↓ + Enter picks a tone without the mouse
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Down or Key.Up) || vm.Tones.Count == 0) return;
            var index = vm.SelectedTone is { } t ? IndexOf(vm, t) : -1;
            index = e.Key == Key.Down ? index + 1 : index - 1;
            vm.SelectedTone = vm.Tones[System.Math.Clamp(index, 0, vm.Tones.Count - 1)];
            ToneList.ScrollIntoView(vm.SelectedTone);
            e.Handled = true;
        };
        Opened += (_, _) =>
        {
            if (vm.SelectedTone is { } tone) ToneList.ScrollIntoView(tone);
            SearchBox.Focus();
        };
    }

    private static int IndexOf(ToneBrowserViewModel vm, ToneEntry tone)
    {
        for (var i = 0; i < vm.Tones.Count; i++)
            if (vm.Tones[i] == tone) return i;
        return -1;
    }

    private void Accept()
    {
        if (DataContext is not ToneBrowserViewModel { SelectedTone: { } tone } vm) return;
        vm.Remember();
        Close(tone.Ref);
    }
}
