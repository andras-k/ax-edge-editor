namespace AxEdgeEditor.Core.Tests;

/// <summary>
/// Waits for something a background sender does (live edit, audition) instead of a fixed delay, which was too short
/// on slow CI runners (macOS). Polls until <c>condition</c> holds or the timeout ends; the asserts that follow report
/// what is still wrong.
/// </summary>
public static class Eventually
{
    public static async Task True(Func<bool> condition, int timeoutMs = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && sw.ElapsedMilliseconds < timeoutMs) await Task.Delay(20);
    }
}
