using Anima.Engine;

namespace Anima.C2E.Session;

/// <summary>
/// The world's own thread: the engine's <see cref="WorldSession"/> over C2E's
/// <see cref="WorldRequests"/>, plus the C2E hooks: the DS frame rate and the input drop while paused. Everything that
/// touches the world runs there, queued with <see cref="Invoke"/> (the host's input, live CAOS).
/// </summary>
sealed class WorldThread
{
    public readonly WorldRequests Requests;
    public readonly WorldSession Session;
    public C2EWorld World => Requests.World;
    public WorldLoop Loop => Session.Loop;
    /// <summary>False: paused (no ticks; requests and <see cref="Frame"/> go on).</summary>
    public bool Running { get => Session.Running; set => Session.Running = value; }
    /// <summary>Ticks per second, or null for the world's own rate (BUZZ); &lt;= 0 runs as fast as possible.</summary>
    public double? TicksPerSecond { get => Session.TicksPerSecond; set => Session.TicksPerSecond = value; }
    /// <summary>The host's frame, on the world thread; 20 a second as in DS (<see cref="WorldLoop.FrameRate"/>).</summary>
    public Action? Frame { get => Loop.Frame; set => Loop.Frame = value; }
    /// <summary>A quit or abort request; the thread stops after it.</summary>
    public Action<WorldRequest>? Ended { get => Session.Ended; set => Session.Ended = value; }

    public WorldThread(C2EWorld world)
    {
        Requests = new(world) { Log = Console.WriteLine };
        Session = new WorldSession(Requests);
        Loop.FrameRate = 20;
        Loop.CatchUpSeconds = 0.25;
        Loop.Paused = () => World.Input.Drop();   // no tick: UpdateApp's flush still drops the events (approx: no WPAU)
    }

    public Task<T> Invoke<T>(Func<T> f) => Session.Invoke(f);

    /// <summary>Runs until a quit or abort request.</summary>
    public void Run() => Session.Run();
}
