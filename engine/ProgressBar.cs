namespace Anima.Engine;

/// <summary>App::StartProgressBar @005502C0 / UpdateProgressBar @00550A90 / EndProgressBar @00550AE0 as a hook for a
/// front end: loading counts the bootstrap's .cos files, saving shows while the world is written. Not world state.
/// show(saving, done, total); total 0 takes the bar down.</summary>
public sealed class ProgressBar(Action<bool, int, int> show)
{
    bool saving;
    int done, total;

    public void Start(bool save, int intervals) { (saving, done, total) = (save, 0, Math.Max(1, intervals)); show(saving, done, total); }
    public void Step() { if (total > 0) show(saving, Math.Min(++done, total), total); }
    public void End() { total = 0; show(saving, 0, 0); }
}
