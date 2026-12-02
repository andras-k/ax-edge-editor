using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using AxEdgeEditor.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>A wave bank in the browser's first column.</summary>
public sealed record WaveBankRow(WaveBank Bank)
{
    public string Label => Bank.Label;
    public string Description => Bank.Description.Length > 0 ? Bank.Description : Strings.WbInternal;
    public int Count => Bank.Waves.Count;
}

/// <summary>A category in the second column; <see cref="Category"/> null = all.</summary>
public sealed record WaveCategoryRow(string? Category, int Count)
{
    public string Label => Category ?? Strings.TbAll;
    public bool IsEmpty => Count == 0;
    public double Opacity => IsEmpty ? 0.4 : 1.0;
}

/// <summary>What the browser picked: a wave of a bank.</summary>
public sealed record WavePick(WaveBank Bank, WaveEntry Wave);

/// <summary>
/// The wave browser (banks → categories → waves, with a search), like Zenology's. It only picks; the tone editor
/// writes WAVE GROUP, WAVE GROUP ID and WAVE L/R. The names come from the unit (<see cref="Services.WaveLibrary"/>).
/// </summary>
public sealed partial class WaveBrowserViewModel : ViewModelBase
{
    private static string? _lastCategory; // remembered while the app runs

    private readonly Func<bool, Action<int, int>, Task<WaveList>>? _reload;
    private readonly string? _onlyBank;
    private readonly (string Key, int Number) _current;
    private bool _loading;

    /// <param name="currentBank">Key of the bank the partial uses (<see cref="WaveBank.KeyOf"/>).</param>
    /// <param name="onlyCurrentBank">Wave R: it must come from the bank of wave L, so only that bank is offered.</param>
    /// <param name="reload">Gets the list from the unit (force: read it again even when cached); null when not connected.</param>
    public WaveBrowserViewModel(WaveList list, string currentBank, int currentNumber, string currentLabel, string title,
        bool onlyCurrentBank, Func<bool, Action<int, int>, Task<WaveList>>? reload)
    {
        Title = title;
        CurrentLabel = currentLabel;
        _current = (currentBank, currentNumber);
        _onlyBank = onlyCurrentBank ? currentBank : null;
        _reload = reload;
        SetList(list);
    }

    public string Title { get; }
    public string CurrentLabel { get; }

    [ObservableProperty]
    public partial IReadOnlyList<WaveBankRow> Banks { get; private set; } = [];

    [ObservableProperty]
    public partial WaveBankRow? SelectedBank { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<WaveCategoryRow> Categories { get; private set; } = [];

    [ObservableProperty]
    public partial WaveCategoryRow? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<WaveEntry> Waves { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept), nameof(SelectionLabel))]
    public partial WaveEntry? SelectedWave { get; set; }

    public bool CanAccept => SelectedWave is not null && SelectedBank is not null && !IsReading;

    public string SelectionLabel => SelectedWave is { } w && SelectedBank is { } b
        ? $"{b.Label} {w.NumberLabel}  {w.Name}"
        : Localization.Format(Strings.WbNow, CurrentLabel);

    public WavePick? Result => SelectedWave is { } w && SelectedBank is { } b ? new WavePick(b.Bank, w) : null;

    // ---------------- reading from the unit ----------------

    public bool CanReload => _reload is not null && !IsReading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanReload), nameof(CanAccept), nameof(EmptyMessage), nameof(IsEmpty))]
    public partial bool IsReading { get; private set; }

    [ObservableProperty]
    public partial string ReadStatus { get; private set; } = "";

    [ObservableProperty]
    public partial double ReadProgress { get; private set; }

    /// <summary>Opens without names (none cached yet): read them at once when connected.</summary>
    public bool NeedsList => Banks.Count == 0 && _reload is not null;

    /// <summary>Reads the names from the unit again (the button).</summary>
    [RelayCommand]
    private Task Reload() => ReadAsync(force: true);

    /// <summary>Gets the names when the browser opened without any.</summary>
    public Task LoadAsync() => ReadAsync(force: false);

    private async Task ReadAsync(bool force)
    {
        if (_reload is null || IsReading) return;
        IsReading = true;
        ReadStatus = Strings.WbReading;
        ReadProgress = 0;
        try
        {
            var list = await _reload(force, (done, total) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                ReadProgress = total == 0 ? 0 : 100.0 * done / total;
                ReadStatus = Localization.Format(Strings.WbReadingProgress, done, total);
            }));
            ReadStatus = "";
            SetList(list);
        }
        catch (Exception ex)
        {
            ReadStatus = Localization.Format(Strings.WbReadFailed, ex.Message);
        }
        finally
        {
            IsReading = false;
        }
    }

    // ---------------- lists ----------------

    public string? EmptyMessage => Waves.Count > 0 || IsReading ? null
        : Banks.Count == 0 ? (_reload is null ? Strings.WbNeedsUnit : Strings.WbNoList)
        : Strings.WbNoMatch;

    public bool IsEmpty => Waves.Count == 0 && !IsReading;

    private void SetList(WaveList list)
    {
        _loading = true;
        Banks = list.Banks.Where(b => _onlyBank is null || b.Key == _onlyBank).Select(b => new WaveBankRow(b)).ToList();
        var bank = Banks.FirstOrDefault(b => b.Bank.Key == _current.Key) ?? Banks.FirstOrDefault();
        SelectedBank = bank;
        var wave = bank?.Bank.Find(_current.Number) is { } w && bank.Bank.Key == _current.Key ? w : null;
        UpdateCategories(wave is null ? _lastCategory : _lastCategory == wave.Category ? _lastCategory : null);
        _loading = false;
        UpdateWaves();
        SelectedWave = wave is not null && Waves.Contains(wave) ? wave : null;
        OnPropertyChanged(nameof(SelectionLabel));
        OnPropertyChanged(nameof(NeedsList));
    }

    private void UpdateCategories(string? keep)
    {
        var waves = SelectedBank?.Bank.Waves ?? [];
        var rows = new List<WaveCategoryRow> { new(null, waves.Count) };
        rows.AddRange(WaveCategories.All.Select(c => new WaveCategoryRow(c, waves.Count(w => w.Category == c))));
        Categories = rows;
        SelectedCategory = rows.FirstOrDefault(r => r.Category == keep && !r.IsEmpty) ?? rows[0];
    }

    partial void OnSelectedBankChanged(WaveBankRow? value)
    {
        if (_loading) return;
        _loading = true;
        UpdateCategories(SelectedCategory?.Category);
        _loading = false;
        UpdateWaves();
    }

    partial void OnSelectedCategoryChanged(WaveCategoryRow? value) => UpdateWaves();

    partial void OnSearchChanged(string value) => UpdateWaves();

    private void UpdateWaves()
    {
        if (_loading) return;
        var selected = SelectedWave;
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Waves = (SelectedBank?.Bank.Waves ?? [])
            .Where(w => SelectedCategory?.Category is not { } c || w.Category == c)
            .Where(w => words.All(word => w.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
                                          || w.NumberLabel.Contains(word) || w.Category.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        SelectedWave = selected is not null && Waves.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SelectionLabel));
    }

    /// <summary>Remembers the category; called when the browser closes with a wave picked.</summary>
    public void Remember() => _lastCategory = SelectedCategory?.Category;

    /// <summary>Forgets the remembered category (tests).</summary>
    public static void Forget() => _lastCategory = null;
}
