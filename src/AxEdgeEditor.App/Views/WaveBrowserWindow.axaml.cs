using Avalonia.Controls;
using Avalonia.Input;
using AxEdgeEditor.App.ViewModels;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.App.Views;

/// <summary>Picks a PCM wave. Closes with the chosen <see cref="WavePick"/>, or null when cancelled.</summary>
public partial class WaveBrowserWindow : Window
{
    public WaveBrowserWindow() => InitializeComponent();

    public WaveBrowserWindow(WaveBrowserViewModel vm) : this()
    {
        DataContext = vm;
        OkButton.Click += (_, _) => Accept();
        CancelButton.Click += (_, _) => Close(null);
        WaveList.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control { DataContext: WaveEntry }) Accept();
        };
        // arrow keys in the search box move through the list: type, ↓, Enter
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Down or Key.Up) || vm.Waves.Count == 0) return;
            var index = vm.SelectedWave is { } w ? IndexOf(vm, w) : -1;
            index = e.Key == Key.Down ? index + 1 : index - 1;
            vm.SelectedWave = vm.Waves[System.Math.Clamp(index, 0, vm.Waves.Count - 1)];
            WaveList.ScrollIntoView(vm.SelectedWave);
            e.Handled = true;
        };
        Opened += async (_, _) =>
        {
            if (vm.SelectedWave is { } wave) WaveList.ScrollIntoView(wave);
            SearchBox.Focus();
            if (vm.NeedsList) await vm.LoadAsync();
        };
    }

    private static int IndexOf(WaveBrowserViewModel vm, WaveEntry wave)
    {
        for (var i = 0; i < vm.Waves.Count; i++)
            if (vm.Waves[i] == wave) return i;
        return -1;
    }

    private void Accept()
    {
        if (DataContext is not WaveBrowserViewModel { CanAccept: true, Result: { } pick } vm) return;
        vm.Remember();
        Close(pick);
    }
}
