namespace Anima.C2E.Session;

/// <summary>Saved worlds: loading one, and the world switcher (--worlds).</summary>
sealed class WorldSwitcher(WorldSetup setup, WorldBuilder builder)
{
    string InstallDir => setup.InstallDir;

    /// <summary>The first world a host shows, on its world thread (not yet looping): with a My Worlds folder
    /// the Startup world (the switcher), whose OPEN requests come back here; otherwise worldPath if it exists, else a new
    /// world. The thread's <see cref="WorldRequests.WorldPath"/> is where SAVE writes.</summary>
    public static WorldThread Open(WorldSetup setup, string? worldsDir, string? worldPath)
    {
        var builder = new WorldBuilder(setup);
        var switcher = new WorldSwitcher(setup, builder);
        if (worldsDir != null) setup.BootC3 = false;   // the switcher is a bootstrap agent

        C2EWorld world;
        bool load = false;
        if (worldsDir != null) (world, worldPath) = switcher.OpenWorld(worldsDir, "Startup", null);
        else
        {
            load = worldPath != null && File.Exists(worldPath);
            world = load ? switcher.LoadWorld(worldPath!) : builder.NewWorld();
            WorldReport.LogErrors(world);
        }
        var worldThread = new WorldThread(world) { Requests = { WorldPath = worldPath } };
        if (worldsDir != null) worldThread.Requests.OpenWorld = (name, from) => switcher.OpenWorld(worldsDir, name, from, worldThread.Requests);
        if (load) Console.WriteLine($"loaded {worldPath} at tick {world.Tick}");
        return worldThread;
    }

    /// <summary>A saved world: read, the new-folder check, event 128. before: sets what a script may ask for first.</summary>
    public C2EWorld LoadWorld(string path, Action<C2EWorld>? before = null)
    {
        var w = WorldFile.Load(File.ReadAllBytes(path), InstallDir);
        setup.ApplyEame(w);
        before?.Invoke(w);
        var added = Bootstrap.CheckNewFolders(w, InstallDir,
            Path.GetDirectoryName(Path.GetFullPath(path)));
        foreach (var r in added) Console.WriteLine($"new in {path}: {r.Folder}/{r.File}: {r.Status}");
        if (added.Count > 0) w.RefreshFromGameVariables();
        w.WorldLoaded();
        return w;
    }

    /// <summary>--worlds: World::Load's three paths for DIR/&lt;name>. EAME and BUZZ are the app's,
    /// kept. session: its front-end hooks go on the new world before any script, and its bar shows the load.</summary>
    public (C2EWorld World, string? SavePath) OpenWorld(string worldsDir, string name, C2EWorld? from, WorldRequests? session = null)
    {
        var list = new WorldList { Root = worldsDir };
        string folder = list.Folder(name) ?? throw new ArgumentException($"not a world name: '{name}'");
        bool startup = name.Equals("Startup", StringComparison.OrdinalIgnoreCase);
        string? path = startup ? null : Path.Combine(folder, "terrarium.world");
        void Setup(C2EWorld w)
        {
            var caos = w.Caos ??= new C2ECaos(w, InstallDir);
            caos.Files.Worlds.Root = worldsDir;
            w.WorldName = w.WorldUid = name;
            setup.ApplyEame(w);
            session?.Attach(w);
            if (from?.Caos is not { } old) return;
            foreach (var (k, v) in old.World.Eame) caos.World.Eame[k] = v;
            caos.Files.Worlds.TickInterval = old.Files.Worlds.TickInterval;
        }
        C2EWorld world;
        var bar = startup ? null : session?.Progress;   // DS shows none for the startup world
        bar?.Start(false, 1);
        if (path != null && File.Exists(path)) world = LoadWorld(path, Setup);
        else if (path != null && File.Exists(Path.Combine(folder, SaveImport.SaveFileName)))   // the C2E save
            world = WorldBuilder.Imported(SaveImport.Load(folder, InstallDir, setup.Seed, Setup, folder));
        else
        {
            Directory.CreateDirectory(folder);
            world = builder.MapWorld(setup: Setup, startup: startup);
            if (!startup) Bootstrap.CheckNewFolders(world, InstallDir, folder);   // magic.cos
            foreach (var r in builder.BootFiles!.Where(r => r.Status.StartsWith("stopped")))
                Console.WriteLine($"bootstrap {r.Folder}/{r.File}: {r.Status}");
        }
        bar?.End();
        WorldReport.LogErrors(world);
        return (world, path);
    }
}
