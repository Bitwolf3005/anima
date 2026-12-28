using Anima.Engine;

namespace Anima.C2E.Session;

/// <summary>
/// The world's requests to the application (App::UpdateApp @0054E000), handled between ticks: a pending save, then quit,
/// then load, and BUZZ's tick rate. No thread and no console: it reports back through <see cref="Handle"/>'s result
/// and <see cref="Log"/>.
/// </summary>
sealed class WorldRequests(C2EWorld world) : IWorldRequests
{
    public C2EWorld World = world;
    IWorld IWorldRequests.World => World;
    /// <summary>World ticks per second, from BUZZ's interval (<see cref="WorldList.TickInterval"/>, the one default:
    /// 50 ms, 20 a second).</summary>
    public double TicksPerSecond =>
        1000.0 / Math.Clamp(World.GameFolder?.Worlds.TickInterval ?? WorldList.DefaultTickInterval, 1, 1000);

    /// <summary>Where SAVE writes (--world); null: saving is off.</summary>
    public string? WorldPath;
    /// <summary>--worlds: builds the world LOAD asked for (from the one it replaces).</summary>
    public Func<string, C2EWorld, (C2EWorld World, string? SavePath)>? OpenWorld;
    /// <summary>ErrorDialog @00476950 (ErrorMessageHandler::ShowErrorMessage @0047FE60): modal, title and text in,
    /// 0 Continue, 1 Quit, 2 Brutal Abort out. Null (no window): Continue. Menus are not a gap: DS has none.</summary>
    public Func<string, string, int>? AskError;
    /// <summary>The host's log lines (a load, a failed request).</summary>
    public Action<string>? Log;
    /// <summary>The front end's progress bar (loading, saving) and SNAP's renderer: the session's, not a world's;
    /// <see cref="Attach"/> hands them to each world before its scripts run.</summary>
    public ProgressBar? Progress;
    public Func<int, int, int, int, uint[]>? Photographer;

    /// <summary>Gives a world the session's front-end hooks (the first one, and each a LOAD builds).</summary>
    public void Attach(C2EWorld w) { w.Progress = Progress; w.Photographer = Photographer; }

    WorldRequest _ending;

    /// <summary>App::UpdateApp @0054E000, between ticks: a pending save, then quit, then load.</summary>
    public WorldRequest Handle()
    {
        if (World.GameFolder?.Worlds is not { Root: not null } list) return WorldRequest.None;
        string where = "World::Save";
        try
        {
            if (list.PendingSave)
            {
                list.PendingSave = false;
                if (WorldPath != null)
                {
                    Save();
                    // Quit or Abort in the save's error dialog ends here, as DS does: no attic move
                    if (_ending != WorldRequest.None) return _ending;
                    World.GameFolder!.MoveFilesToAttic();
                }
            }
            if (list.QuitRequested) return WorldRequest.Quit;
            if (list.PendingLoad is not { } name || OpenWorld == null) return WorldRequest.None;
            list.PendingLoad = null;
            where = "World::Load";
            var (world, path) = OpenWorld(name, World);
            World = world;
            WorldPath = path;
            Log?.Invoke($"world: {name}, tick {world.Tick}");
            return WorldRequest.Loaded;
        }
        catch (Exception e)
        {   // DS retries the .bak file; here the current world stays
            list.PendingLoad = null;
            Log?.Invoke($"world request failed: {e}");
            return ShowError(where, e.Message);
        }
    }

    void Save()
    {
        if (WorldPath == null) throw new InvalidOperationException("no --world file to save to");
        var bar = Progress;
        bar?.Start(true, 1);
        try { SaveFiles(WorldPath); bar?.Step(); }
        finally { bar?.End(); }
    }

    void SaveFiles(string worldPath)
    {
        WriteAtomic(worldPath, WorldFile.Save(World));
        string saved = Path.GetFileName(worldPath);
        if (World.GameFolder?.Worlds is { Root: not null } list)
        {
            string folder = Path.GetDirectoryName(worldPath)!;
            list.WritePassword(folder);
            try
            {   // the C2E save too, for a world that came from one
                if (SaveBuild.SaveTo(World, folder)) saved += " and " + SaveImport.SaveFileName;
            }
            catch (Exception e)
            {   // terrarium.world is written; the C2E save stays as it was
                Log?.Invoke($"DS save not written: {e}");
                World.Note($"DS save not written: {e.Message}");
                _ending = ShowError("World::Save", e.Message);
                if (_ending != WorldRequest.None) return;   // quitting: no "saved to" note
            }
        }
        World.Note($"saved to {saved}");
    }

    WorldRequest ShowError(string where, string message) => AskError?.Invoke(where, message) switch
    {
        1 => WorldRequest.Quit,
        2 => WorldRequest.Abort,
        _ => WorldRequest.None,
    };

    static void WriteAtomic(string path, byte[] data)
    {
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, true);
    }
}
