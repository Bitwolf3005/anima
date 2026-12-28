namespace Anima.C2E.Session;

/// <summary>What a command's world is made from: the settings and the options that set them. <see cref="WorldBuilder"/> makes it.</summary>
sealed class WorldSetup
{
    string? game;
    public string Game { get => game ?? GameInstall.Default; set => game = value; }
    public string? GenomePath;
    public int Sex = 2;
    public uint Seed = 0x2468ACE1;
    public bool Pair;
    public (int W, int H)? Window;
    public bool BootC3;    // BootC3: the Steam C3 Bootstrap on a DS map world
    public string? FromSave;
    /// <summary>--tally PREFIX: which scripts' run counts <see cref="WorldReport.PrintTally"/> prints.</summary>
    public string? TallyPrefix;
    /// <summary>EAME the command line sets before any world exists (App::ProcessCommandLine: the screen saver's
    /// engine_screensaver / engine_scrconfig). Ours keeps EAME with the world, so each new world gets these before its
    /// scripts (<see cref="ApplyEame"/>); a LOAD then copies the old world's EAME over them.</summary>
    public readonly Dictionary<string, Anima.C2E.Caos.CaosVar> Eame = new();

    /// <summary>App::ProcessCommandLine @005511F0: the screen saver's switches (/s, /c) become the EAME variables
    /// engine_screensaver and engine_scrconfig, which the bootstrap reads (the host's HostWindow.ScreenSaver.cs).</summary>
    public void ScreenSaver(bool saver, bool config)
    {
        if (saver) Eame["engine_screensaver"] = Anima.C2E.Caos.CaosVar.Of(1);
        if (config) Eame["engine_scrconfig"] = Anima.C2E.Caos.CaosVar.Of(1);
    }

    public void ApplyEame(C2EWorld w)
    {
        if (Eame.Count == 0 || w.Caos?.World is not { } cw) return;
        foreach (var (k, v) in Eame) cw.Eame[k] = v;
    }

    public string InstallDir => GameInstall.InstallDir(Game);

    /// <summary>The game install: every command that reads it (<see cref="GameCommand"/>).</summary>
    public void AddGameOption(CommandOptions o) =>
        o.Value("--game", "DIR", "the Creatures Docking Station install", v => Game = v);

    /// <summary>What every command with a world takes besides --game (the terrarium's <c>WorldCommand</c>).</summary>
    public void AddWorldOptions(CommandOptions o)
    {
        o.Value("--seed", "HEX", "the world's random seed (default 2468ACE1)", v => Seed = CommandOptions.Hex(v))
         .Value("--quirk", "NAME=fix|engine", "an engine bug switch, or all=fix", v => C2EWorld.DefaultQuirks.Apply(v));
    }

    /// <summary>A world from a C2E save.</summary>
    public void AddSaveOption(CommandOptions o) =>
        o.Value("--from-save", "PATH", "start from a DS save (the file or its world folder) instead of the bootstrap; "
                + "no creatures are added", v => FromSave = Path.GetFullPath(v));

    public void AddTallyOption(CommandOptions o) =>
        o.Value("--tally", "PREFIX", "at the end, script runs whose \"f g s e\" starts with PREFIX", v => TallyPrefix = v);

    /// <summary>The bootstrap choice and the main camera, for a world that is built here.</summary>
    public void AddBuildOptions(CommandOptions o) =>
        o.Value("--bootstrap", "all|c3", "every DS bootstrap file (all, the default), or C3's too (c3)", v =>
         {
             if (v is not ("all" or "c3")) throw new ArgumentException("all|c3");
             BootC3 = v == "c3";
         })
         .Value("--window", "WxH", "DS's window client size (default: user.cfg)", v =>
         {
             var p = v.Split('x');
             Window = (int.Parse(p[0]), int.Parse(p[1]));
         });

    /// <summary>The starting creatures of a new world.</summary>
    public void AddCreatureOptions(CommandOptions o, bool pairOption = true)
    {
        o.Value("--genome", "FILE", "default: <game>/Docking Station/Genetics/norn.bondi.48.gen", v => GenomePath = v)
         .Value("--sex", "1|2", "1 male, 2 female (default 2)", v => Sex = int.Parse(v));
        if (pairOption) o.Flag("--pair", "a second norn of the other sex", () => Pair = true);
    }
}
