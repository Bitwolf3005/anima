namespace Anima.C2E.Game;

/// <summary>DS's new-world sequence: the engine's empty map, the DS layer, the creatures' body art,
/// the main camera, then the bootstrap, whose !map.cos builds the map. Every caller that wants a fresh DS
/// world goes through here; a world from a save goes through <see cref="SaveImport"/>.</summary>
public static class GameStart
{
    public sealed record Options
    {
        public uint Seed = 0x2468ACE1;
        /// <summary>DS's window client size; null reads user.cfg (<see cref="CameraSet.WindowClientSize"/>).</summary>
        public (int W, int H)? Window;
        /// <summary>Replaces time(NULL), for reproducible runs; set before any history event is stamped.</summary>
        public Func<int>? Clock;
        /// <summary>Runs after the world exists and before any script (EAME from the command line, the world's name).</summary>
        public Action<C2EWorld>? BeforeScripts;
        /// <summary>Only the startup files (<see cref="Bootstrap.InstallStartup"/>), not the whole bootstrap.</summary>
        public bool StartupOnly;
        /// <summary>A C3 bootstrap folder to run as well.</summary>
        public string? C3BootDir;
    }

    public static string DefaultBackground(string installDir) =>
        GameInstall.UserSettings(installDir).Get("Default Background") ?? "GreatOutdoors";

    /// <summary>A DS world with no creatures, and the bootstrap files' results.</summary>
    public static (C2EWorld World, List<Bootstrap.FileResult> Boot) NewWorld(string installDir, Options o)
    {
        var w = C2ELayer.Use(C2EWorld.NewC2EWorld(o.Seed, DefaultBackground(installDir)));
        w.UseBodyArt(installDir);                     // the creatures' bodies, before any creature
        if (o.Clock != null) w.RealWorldTime = o.Clock;
        w.Automata.ClearSmellField();                 // smells come from the map's emitters, not a save's agents
        // DS's main camera exists before any script; !map.cos ends with `meta 0 -1 -1 0`
        var (ww, wh) = o.Window ?? CameraSet.WindowClientSize(installDir);
        w.Cameras.StartMain(ww, wh);
        w.Cameras.SetMetaRoom(0, -1, -1, false);
        o.BeforeScripts?.Invoke(w);
        var boot = o.StartupOnly ? Bootstrap.InstallStartup(w, installDir) : Bootstrap.Install(w, installDir, o.C3BootDir);
        return (w, boot);
    }
}
