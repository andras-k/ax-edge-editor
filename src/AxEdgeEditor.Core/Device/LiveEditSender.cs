using AxEdgeEditor.Core.Diagnostics;
using AxEdgeEditor.Core.Model;

namespace AxEdgeEditor.Core.Device;

/// <summary>
/// Live edit without flooding the unit: changes are collected per block and sent to the Temporary Program
/// at most every <see cref="Interval"/>, always with the latest values. Dragging a slider through 60 values
/// becomes a handful of messages instead of 60 (over Bluetooth the flood made Windows stop sending at all).
/// </summary>
public sealed class LiveEditSender : IDisposable
{
    private readonly AxEdgeSession _session;
    private ProgramData _program;
    private readonly Dictionary<string, (int Start, int End)> _pending = [];
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public TimeSpan Interval { get; init; } = TimeSpan.FromMilliseconds(40);

    /// <summary>Raised when sending fails (e.g. the connection dropped).</summary>
    public event Action<Exception>? Failed;

    public LiveEditSender(AxEdgeSession session, ProgramData program)
    {
        _session = session;
        _program = program;
        _loop = Task.Run(LoopAsync);
    }

    public void Enqueue(ByteChange change)
    {
        lock (_pending)
        {
            var end = change.Offset + change.Length;
            _pending[change.Block] = _pending.TryGetValue(change.Block, out var r)
                ? (Math.Min(r.Start, change.Offset), Math.Max(r.End, end))
                : (change.Offset, end);
        }
        if (_signal.CurrentCount == 0) _signal.Release();
    }

    /// <summary>Queues the whole program (after switching live edit on or reverting).</summary>
    public void EnqueueAll()
    {
        foreach (var block in Source.Blocks)
            Enqueue(new ByteChange(block.Def.Name, 0, block.Def.Length));
    }

    /// <summary>The program whose bytes are sent – the edited one, or the saved one while comparing A/B.</summary>
    public ProgramData Source => Volatile.Read(ref _program);

    /// <summary>
    /// Makes the unit play another version of the same program (A/B comparison: saved ↔ edited). Only the bytes that
    /// differ between the two are sent; changes still queued are sent from the new source.
    /// </summary>
    public void SwitchTo(ProgramData program)
    {
        var previous = Interlocked.Exchange(ref _program, program);
        if (ReferenceEquals(previous, program)) return;
        foreach (var change in Differences(previous, program)) Enqueue(change);
    }

    /// <summary>One range per block covering every byte that differs between two versions of a program.</summary>
    public static IEnumerable<ByteChange> Differences(ProgramData a, ProgramData b)
    {
        foreach (var block in b.Blocks)
        {
            var x = a.Block(block.Def.Name).Data;
            var y = block.Data;
            var first = -1;
            var last = -1;
            for (var i = 0; i < y.Length; i++)
            {
                if (x[i] == y[i]) continue;
                if (first < 0) first = i;
                last = i;
            }
            if (first >= 0) yield return new ByteChange(block.Def.Name, first, last - first + 1);
        }
    }

    private async Task LoopAsync()
    {
        var ct = _stop.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _signal.WaitAsync(ct);
                List<ByteChange> batch;
                lock (_pending)
                {
                    batch = _pending.Select(kv => new ByteChange(kv.Key, kv.Value.Start, kv.Value.End - kv.Value.Start)).ToList();
                    _pending.Clear();
                }
                foreach (var change in batch)
                {
                    try
                    {
                        _session.WriteTemporary(Source, change);
                    }
                    catch (Exception ex)
                    {
                        Log.Error("LiveEdit", $"sending {change.Block}+{change.Offset} failed", ex);
                        Failed?.Invoke(ex);
                    }
                }
                await Task.Delay(Interval, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _loop.Wait(500); } catch (AggregateException) { }
        _stop.Dispose();
    }
}
