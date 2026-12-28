namespace Anima.C2E.Session;

/// <summary>Makes a command's world from its <see cref="WorldSetup"/>: new (with creatures), a DS map, or a C2E save's state.</summary>
sealed class WorldBuilder(WorldSetup opts)
{
    /// <summary>The last MapWorld's bootstrap results (--bootstrap all).</summary>
    public List<Bootstrap.FileResult>? BootFiles;

    byte[]? genome;

    string InstallDir => opts.InstallDir;

    internal static C2EWorld Imported(SaveImport.Result r)
    {
        Console.Error.WriteLine($"from-save: {r.World.Agents.Count(a => !a.Garbage)} agents at tick {r.World.Tick}; not held: " +
                                string.Join(", ", r.Skipped.Select(kv => $"{kv.Key} {kv.Value}")));
        return r.World;
    }

    /// <summary>The command's world: the save's state (--from-save), or a new world with its starting creatures.</summary>
    public C2EWorld NewWorld(Func<int>? clock = null)
    {
        genome ??= File.ReadAllBytes(opts.GenomePath ??= Path.Combine(InstallDirs.For(InstallDir)[InstallDirs.Genetics], "norn.bondi.48.gen"));
        if (opts.FromSave != null)
        {   // a C2E save's live state
            return Imported(SaveImport.Load(opts.FromSave, InstallDir, opts.Seed, opts.ApplyEame));
        }
        var m = MapWorld(clock);                 // the creatures at the map's start point
        m.AddCreature(genome, opts.Sex, m.StartX, "Pip");
        if (opts.Pair) m.AddCreature(genome, 3 - opts.Sex, m.StartX + 30, "Tam");
        return m;
    }

    /// <summary>A DS world with no creatures (<see cref="GameStart.NewWorld"/>), with this command's options.</summary>
    public C2EWorld MapWorld(Func<int>? clock = null, Action<C2EWorld>? setup = null, bool startup = false)
    {
        var (m, boot) = GameStart.NewWorld(InstallDir, new GameStart.Options
        {
            Seed = opts.Seed, Window = opts.Window, Clock = clock, StartupOnly = startup,
            C3BootDir = opts.BootC3 ? InstallDirs.For(InstallDir).Aux(InstallDirs.BootstrapDir).FirstOrDefault() : null,
            BeforeScripts = w => { opts.ApplyEame(w); setup?.Invoke(w); },
        });
        BootFiles = boot;
        return m;
    }
}
