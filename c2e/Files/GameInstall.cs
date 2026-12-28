namespace Anima.C2E.Files;

/// <summary>Where the Creatures Docking Station install is: the folder holding machine.cfg (Bootstrap, Images,
/// user.cfg, My Worlds, ..., found through <see cref="InstallDirs"/>). A game folder that holds the install as its
/// <see cref="Folder"/> subfolder is accepted too.</summary>
public static class GameInstall
{
    /// <summary>The install's subfolder name in a game folder.</summary>
    public const string Folder = "Docking Station";

    /// <summary>Env var that names the install used when no <c>--game</c> is given.</summary>
    public const string EnvVar = "ANIMA_GAME";

    /// <summary>The install used when no <c>--game</c> is given: <see cref="EnvVar"/>, else the working directory when
    /// it is an install, else a default built into this assembly (metadata AnimaDefaultGame), else none. Runs write to
    /// the install's worlds, so point it at a copy of DS, not the player's own. An exe may set it at start-up.</summary>
    public static string Default
    {
        get => def ??= Environment.GetEnvironmentVariable(EnvVar) is { Length: > 0 } g ? g
            : FromWorkingDirectory()
              ?? typeof(GameInstall).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                  .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "AnimaDefaultGame")?.Value
              ?? throw new NoInstallException();
        set => def = value;
    }
    static string? def;

    /// <summary>App::InitConfigFiles @005578B0 reads machine.cfg from the working directory (after moving there from the
    /// registry's Main Directory, which is not read here). So the working directory counts as an install when it
    /// holds machine.cfg, or holds an install as its <see cref="Folder"/>.</summary>
    static string? FromWorkingDirectory()
    {
        string cwd = Directory.GetCurrentDirectory();
        return IsInstall(cwd) || IsInstall(Path.Combine(cwd, Folder)) ? cwd : null;
    }

    static bool IsInstall(string dir) => File.Exists(Path.Combine(dir, "machine.cfg"));

    /// <summary>The install folder (holding machine.cfg) of <paramref name="game"/> (default <see cref="Default"/>):
    /// the folder itself when it holds machine.cfg, else its <see cref="Folder"/> subfolder.</summary>
    public static string InstallDir(string? game = null)
    {
        game ??= Default;
        return IsInstall(game) ? game : Path.Combine(game, Folder);
    }

    static readonly Dictionary<string, Configurator> userSettings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>App's user.cfg (App::UserSettings): one per install folder, read once and shared by the camera,
    /// the music, the world builder and the host, which writes it back at shutdown.</summary>
    public static Configurator UserSettings(string installDir)
    {
        lock (userSettings)
        {
            string key = Path.GetFullPath(installDir);
            if (!userSettings.TryGetValue(key, out var cfg)) userSettings[key] = cfg = new Configurator(Path.Combine(key, "user.cfg"));
            return cfg;
        }
    }
}
