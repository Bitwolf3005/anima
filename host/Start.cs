namespace Anima.Host;

/// <summary>How the host starts DS. With a My Worlds folder it starts as the original game does, in the Startup
/// world (the switcher, which loads, saves and quits). Without --worlds the folder is machine.cfg's "Worlds Directory";
/// only --world FILE (a new world from the bootstrap, or that saved world file) or --from-save SAVE starts elsewhere.</summary>
sealed class WorldStart
{
    public readonly WorldSetup Setup = new();
    public string? WorldPath, WorldsDir;
    /// <summary>The music, set by <see cref="Open"/>.</summary>
    public MusicHost? Music;
    /// <summary>The body-part and overlay sprites, the world's cached set (<see cref="BodySprites.For"/>); set by
    /// <see cref="Open"/>, null: none.</summary>
    public BodySprites? BodyArt;

    /// <summary>The options that decide which world starts and how it is made; the host's own go beside them.</summary>
    public CommandOptions Options(CommandOptions o)
    {
        Setup.AddGameOption(o);
        Setup.AddWorldOptions(o);
        Setup.AddSaveOption(o);
        Setup.AddBuildOptions(o);
        Setup.AddCreatureOptions(o);
        return o.Value("--world", "FILE", "load FILE if it exists; SAVE writes it", v => WorldPath = Path.GetFullPath(v))
                .Value("--worlds", "DIR", "My Worlds (default: the install's machine.cfg Worlds Directory): start in the Startup world (the switcher) as DS does; each world is "
                       + "DIR/<name>/terrarium.world, written by SAVE (without one, a DS save in the folder is loaded)",
                       v => WorldsDir = Path.GetFullPath(v));
    }

    /// <summary>The world to show, on its world thread with live CAOS (not yet looping); also <see cref="Music"/> and <see cref="BodyArt"/>.</summary>
    public WorldThread Open()
    {
        // Like the original game: without --worlds or --world, My Worlds is the install's machine.cfg "Worlds Directory"
        WorldsDir ??= WorldPath == null && Setup.FromSave == null ? InstallDirs.For(Setup.InstallDir)[InstallDirs.Worlds] : null;
        var worldThread = WorldSwitcher.Open(Setup, WorldsDir, WorldPath);
        WorldPath = worldThread.Requests.WorldPath;
        Music = new MusicHost(Setup.Game);
        BodyArt = BodySprites.For(Setup.InstallDir);
        if (OperatingSystem.IsWindows()) LiveCaos.Start(worldThread);
        return worldThread;
    }
}
