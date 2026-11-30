using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using Avalonia.Threading;
using AxEdgeEditor.App.Resources;
using AxEdgeEditor.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AxEdgeEditor.App.ViewModels;

/// <summary>A finished operation in the status bar's history.</summary>
public sealed record StatusEntry(DateTime Time, string Text, bool IsError)
{
    public string TimeLabel => Time.ToString("HH:mm:ss");
}

/// <summary>
/// The status bar at the bottom of the window: what the editor is doing right now (with progress when it is known)
/// and, when idle, how the last operation ended. Operations may report from any thread.
/// </summary>
public sealed partial class StatusBarViewModel : ViewModelBase
{
    private readonly List<StatusOperation> _active = [];

    /// <summary>Last finished operations, newest first.</summary>
    public ObservableCollection<StatusEntry> History { get; } = [];

    [ObservableProperty]
    public partial string? Text { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasProgress { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial bool IsError { get; set; }

    /// <summary>"+1" when more than one operation runs at once (e.g. a backup while a program loads).</summary>
    [ObservableProperty]
    public partial string? MoreLabel { get; set; }

    public bool HasHistory => History.Count > 0;

    /// <summary>Starts an operation; dispose it (or call Complete/Fail) when done.</summary>
    public StatusOperation Begin(string text) => new(this, text);

    internal void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    internal void Started(StatusOperation op)
    {
        _active.Add(op);
        Show();
    }

    internal void Updated(StatusOperation op)
    {
        if (_active.LastOrDefault() == op) Show();
    }

    internal void Finished(StatusOperation op, string? text, bool error)
    {
        _active.Remove(op);
        if (text is not null)
        {
            History.Insert(0, new StatusEntry(DateTime.Now, text, error));
            while (History.Count > 50) History.RemoveAt(History.Count - 1);
            OnPropertyChanged(nameof(HasHistory));
        }
        if (_active.Count > 0)
        {
            Show();
            return;
        }
        IsBusy = false;
        HasProgress = false;
        MoreLabel = null;
        if (text is not null)
        {
            Text = text;
            IsError = error;
        }
    }

    private void Show()
    {
        var op = _active[^1];
        IsBusy = true;
        IsError = false;
        Text = op.Text;
        HasProgress = op.Fraction is not null;
        Progress = (op.Fraction ?? 0) * 100;
        MoreLabel = _active.Count > 1 ? $"+{_active.Count - 1}" : null;
    }
}

/// <summary>One running operation in the status bar. Thread-safe: every update is marshalled to the UI thread.</summary>
public sealed class StatusOperation : IDisposable
{
    private readonly StatusBarViewModel _bar;
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly string _title;
    private bool _finished;

    internal StatusOperation(StatusBarViewModel bar, string title)
    {
        _bar = bar;
        _title = title;
        Text = title;
        bar.OnUi(() => bar.Started(this));
    }

    internal string Text { get; private set; }
    internal double? Fraction { get; private set; }

    /// <summary>How long the operation has been running, for "loaded in 2.3 s".</summary>
    public TimeSpan Elapsed => _time.Elapsed;

    /// <summary>Known progress: "Loading P012 · 14/25".</summary>
    public void Report(int done, int total, string? detail = null)
    {
        _bar.OnUi(() =>
        {
            if (_finished) return;
            Fraction = total > 0 ? Math.Clamp((double)done / total, 0, 1) : null;
            Text = detail is null ? $"{_title} · {done}/{total}" : $"{_title} · {detail}";
            _bar.Updated(this);
        });
    }

    /// <summary>A new step without known progress: "Connecting to AX-Edge · pairing…".</summary>
    public void Step(string detail)
    {
        _bar.OnUi(() =>
        {
            if (_finished) return;
            Fraction = null;
            Text = $"{_title} · {detail}";
            _bar.Updated(this);
        });
    }

    public void Complete(string? text = null) => Finish(text, error: false);

    public void Fail(string text) => Finish(text, error: true);

    private void Finish(string? text, bool error)
    {
        _bar.OnUi(() =>
        {
            if (_finished) return;
            _finished = true;
            _bar.Finished(this, text, error);
        });
    }

    /// <summary>Ends the operation silently if Complete/Fail was not called (e.g. on an early return).</summary>
    public void Dispose() => Finish(null, error: false);

    /// <summary>"2.3 s" in the UI language.</summary>
    public string Seconds => Localization.Format(Strings.StSeconds, Elapsed.TotalSeconds);
}
