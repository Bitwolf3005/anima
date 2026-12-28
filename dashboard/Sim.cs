using Anima.Engine;
using Anima.C2E.Life.Faculties;

namespace Anima.Dashboard;

/// <summary>
/// One creature in the dashboard world, run on its own thread. Everything that touches the
/// creature (updates, pokes, snapshots) runs on that thread, between updates; the web server
/// only queues work with <see cref="Invoke"/>.
/// </summary>
sealed class Sim
{
    public readonly Names Names;
    readonly byte[] _genome;
    readonly int _sex;
    readonly uint _seed;
    public readonly string GenomePath, Name;

    /// <summary>The creature, its chemical history and its pokes.</summary>
    public Watched W = null!;
    public Creature C => W.C;
    public EngineState Engine = null!;
    public DashboardWorld World = null!;
    public uint Tick;
    /// <summary>Creature updates run so far (one every fourth tick while alive).</summary>
    public long Updates => W.Updates;
    public bool Running { get => Loop.Running; set => Loop.Running = value; }
    /// <summary>World ticks per second; the game runs 20. 0 = as fast as possible.</summary>
    public double TicksPerSecond = 20;
    /// <summary>The creature's thread: ticks at <see cref="TicksPerSecond"/>, owes at most 1000 s of
    /// ticks, no frame.</summary>
    public readonly WorldLoop Loop;

    public Sim(Names names, string genomePath, int sex, uint seed, string name)
    {
        Names = names;
        GenomePath = genomePath;
        _genome = File.ReadAllBytes(genomePath);
        _sex = sex;
        _seed = seed;
        Name = name;
        Loop = new WorldLoop(() => RunTick()) { TicksPerSecond = () => TicksPerSecond, CatchUpSeconds = 1000, Running = false };
        Reset();
    }

    /// <summary>A new creature from the genome, hatched (BORN) at tick 0.</summary>
    public void Reset()
    {
        World = new DashboardWorld { Clock = () => Tick, DescribeScript = DescribeScript };
        Engine = new EngineState(_seed);
        var c = new Creature(_genome, _sex, 0, 1000, Engine, World);
        W = new Watched(c, Names, Path.GetFileName(GenomePath), Name, "C# creature core, empty world");
        World.Creatures[1000] = C;
        C.State.Moniker = Name.ToLowerInvariant();
        // its own name, as CAOS HIST NAME sets it: personal word 0 (GetPlatonicWord(5, 0)),
        // the one word that wakes it. A baby still says its baby word for itself.
        C.Linguistic.SetWord(LinguisticFaculty.Personal, 0, Name, C.Life.Stage, false, Engine.Speech);
        C.Life.Born = true;
        Tick = 0;
        World.Add($"hatched from {Path.GetFileName(GenomePath)} ({(_sex == 1 ? "male" : "female")}, seed {_seed:X8})");
    }

    string DescribeScript(int family, int genus, int species, int eventNo)
    {
        string what = eventNo switch
        {
            0 => "start",
            >= 64 and < 72 => $"involuntary action {eventNo - 64}",
            >= 32 and < 64 => $"action \"{Names.ActionOfScript(eventNo - 32)}\" on a creature",
            >= 16 and < 32 => $"action \"{Names.ActionOfScript(eventNo - 16)}\"",
            _ => $"event {eventNo}",
        };
        return $"asks for script {family} {genus} {species} {eventNo} ({what}): none here";
    }

    /// <summary>One world tick. Returns whether the creature's faculties ran.</summary>
    public bool RunTick()
    {
        bool ran = (int)(Tick % 4) == C.UpdatePhase && C.Life.State != LifeState.Dead;
        bool wasDead = C.Life.State == LifeState.Dead;
        C.Update(Tick);
        Tick++;
        if (ran) W.Record(Tick - 1);
        if (!wasDead && C.Life.State == LifeState.Dead) Running = false;   // stop to look
        return ran;
    }

    /// <summary>Run ticks until the creature has updated once (at most 4 ticks).</summary>
    public void StepUpdate()
    {
        for (int i = 0; i < 4; i++) if (RunTick()) return;
    }

    public Task<T> Invoke<T>(Func<T> f) => Loop.Invoke(f);

    // ------------------------------------------------------------------------------------
    // pokes and the page's documents
    // ------------------------------------------------------------------------------------

    public List<Watched.Poke> Pokes => W.Pokes;

    public Watched.Poke Apply(string label, Action act)
    {
        var p = W.Apply(Tick, label, act);
        Logged(p);
        return p;
    }

    public Watched.Poke Logged(Watched.Poke p)
    {
        World.Add($"poke: {p.Label} ({p.Changes.Count + p.MoreChanges} values changed)");
        return p;
    }

    public string Info() => Snapshot.Info(W);

    public string State(long since, int[] chems, int neuronVar, long eventsSince, long pokesSince) =>
        Snapshot.State(W, Tick, Running, TicksPerSecond, World.Log, since, chems, neuronVar, eventsSince, pokesSince);
}
