using System.Collections.Concurrent;
using System.Diagnostics;

namespace Anima.Engine;

/// <summary>
/// A world's own thread: ticks at <see cref="TicksPerSecond"/>, calls <see cref="Frame"/> at
/// <see cref="FrameRate"/>, and runs the work queued with <see cref="Invoke"/> between ticks. Everything that touches
/// the world runs on this thread. The settings can change at any time from any thread.
/// </summary>
public sealed class WorldLoop(Action tick)
{
    /// <summary>Ticks per second, read every pass; &lt;= 0 runs as fast as possible.</summary>
    public Func<double> TicksPerSecond = () => 20;
    /// <summary>Frames per second; &lt;= 0 calls <see cref="Frame"/> every pass (render as fast as we can).</summary>
    public volatile float FrameRate = 20;
    /// <summary>At most this many seconds of ticks are owed after a stall (plus one tick).</summary>
    public double CatchUpSeconds = 0.25;
    /// <summary>False: paused (no ticks; <see cref="Paused"/>, <see cref="Pass"/> and <see cref="Frame"/> go on).</summary>
    public volatile bool Running = true;

    /// <summary>After each tick; true drops the ticks still owed (e.g. a world request was handled).</summary>
    public Func<bool>? AfterTick;
    /// <summary>Every pass while paused.</summary>
    public Action? Paused;
    /// <summary>Every pass, after the ticks (or <see cref="Paused"/>).</summary>
    public Action? Pass;
    /// <summary>The frame, on this thread, at <see cref="FrameRate"/>.</summary>
    public Action? Frame;

    readonly BlockingCollection<Action> _queue = new();
    volatile bool _stop;

    /// <summary>Ends <see cref="Loop"/> after the current tick (call it on the loop's thread, e.g. from a hook).</summary>
    public void Stop() => _stop = true;

    public Task<T> Invoke<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try { tcs.SetResult(f()); }
            catch (Exception e) { tcs.SetException(e); }
        });
        return tcs.Task;
    }

    /// <summary>Runs until <see cref="Stop"/>.</summary>
    public void Loop()
    {
        var clock = Stopwatch.StartNew();
        double due = 0, last = 0, nextFrame = 0;
        while (!_stop)
        {
            while (_queue.TryTake(out var a)) a();
            double now = clock.Elapsed.TotalSeconds;
            double rate = TicksPerSecond();
            if (!Running) { due = 0; Paused?.Invoke(); }
            else if (rate <= 0)
            {
                var until = now + 0.02;   // flat out, in slices so the queue and frames still get their turn
                while (Running && !_stop && clock.Elapsed.TotalSeconds < until) if (Tick()) break;
                due = 0;
            }
            else
            {
                due = Math.Min(due + (now - last) * rate, rate * CatchUpSeconds + 1);
                while (Running && !_stop && due >= 1) { due--; if (Tick()) due = 0; }
            }
            last = now;
            if (_stop) break;
            Pass?.Invoke();
            if (_stop) break;
            float fps = FrameRate;
            if (fps <= 0 || now >= nextFrame)
            {
                nextFrame = fps <= 0 ? now : nextFrame + 1 / fps < now ? now + 1 / fps : nextFrame + 1 / fps;
                Frame?.Invoke();
            }
            int wait = Running && rate <= 0 || fps <= 0 ? 0
                : (int)Math.Clamp((nextFrame - clock.Elapsed.TotalSeconds) * 1000, 0, 5);
            if (_queue.TryTake(out var b, wait)) b();
        }
    }

    bool Tick()
    {
        tick();
        return AfterTick?.Invoke() ?? false;
    }
}
