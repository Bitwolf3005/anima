namespace Anima.Engine;

/// <summary>
/// A hosted world on its own <see cref="WorldLoop"/>: ticks the current world (also after a LOAD swaps it)
/// at the requested rate unless <see cref="TicksPerSecond"/> overrides it, handles the requests after every tick and
/// every pass (so a request also goes through while paused), and stops on Quit or Abort.
/// </summary>
public sealed class WorldSession
{
    public readonly IWorldRequests Requests;
    public readonly WorldLoop Loop;
    public IWorld World => Requests.World;
    /// <summary>Ticks per second, or null for the world's own rate; &lt;= 0 runs as fast as possible.</summary>
    public double? TicksPerSecond;
    /// <summary>False: paused (no ticks; requests and frames go on).</summary>
    public bool Running { get => Loop.Running; set => Loop.Running = value; }
    /// <summary>After a <see cref="WorldRequest.Loaded"/>, with the new world.</summary>
    public Action<IWorld>? Loaded;
    /// <summary>Quit or Abort; <see cref="Run"/> returns after it.</summary>
    public Action<WorldRequest>? Ended;

    WorldRequest _ending = WorldRequest.None;

    public WorldSession(IWorldRequests requests)
    {
        Requests = requests;
        Loop = new WorldLoop(() => World.RunTick())   // World, not a bound RunTick: a LOAD swaps it
        {
            TicksPerSecond = () => TicksPerSecond ?? Requests.TicksPerSecond,
            AfterTick = Handle,
            Pass = () => Handle(),
        };
    }

    public Task<T> Invoke<T>(Func<T> f) => Loop.Invoke(f);

    /// <summary>One round of requests; true if one was handled (the loop drops the ticks still owed).</summary>
    public bool Handle()
    {
        var r = Requests.Handle();
        if (r == WorldRequest.Loaded) Loaded?.Invoke(World);
        if (r is WorldRequest.Quit or WorldRequest.Abort) { _ending = r; Loop.Stop(); }
        return r != WorldRequest.None;
    }

    /// <summary>Runs until Quit or Abort, then <see cref="Ended"/>; returns the ending.</summary>
    public WorldRequest Run()
    {
        Loop.Loop();
        Ended?.Invoke(_ending);
        return _ending;
    }
}
