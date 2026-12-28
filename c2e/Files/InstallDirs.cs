namespace Anima.C2E.Files;

/// <summary>The install's folders as DirectoryManager::ReadFromConfigurationFiles @0055D0D0 finds them in machine.cfg:
/// "Main Directory" (relative to the install folder, which is the engine's working directory), then each other
/// "X Directory" key, or its default name when the key is missing, relative to the main directory unless rooted.
/// The auxiliary sets ("Auxiliary N X Directory", a docked game's folders) are read by <see cref="Aux"/>.
/// The engine also creates a missing folder; this only reads.</summary>
public sealed class InstallDirs
{
    public const string Sounds = "Sounds Directory", Images = "Images Directory", Genetics = "Genetics Directory",
        BodyData = "Body Data Directory", OverlayData = "Overlay Data Directory", Backgrounds = "Backgrounds Directory",
        Catalogue = "Catalogue Directory", BootstrapDir = "Bootstrap Directory", Worlds = "Worlds Directory",
        ExportedCreatures = "Exported Creatures Directory", ResourceFiles = "Resource Files Directory",
        Journal = "Journal Directory", CreatureDatabase = "Creature Database Directory", Users = "Users Directory";

    /// <summary>Each key's default folder name, in the engine's order (Main Directory's default is the folder itself).</summary>
    static readonly Dictionary<string, string> defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        [Sounds] = "Sounds", [Images] = "Images", [Genetics] = "Genetics", [BodyData] = "Body Data",
        [OverlayData] = "Overlay Data", [Backgrounds] = "Backgrounds", [Catalogue] = "Catalogue", [BootstrapDir] = "Bootstrap",
        [Worlds] = "My Worlds", [ExportedCreatures] = "My Creatures", [ResourceFiles] = "My Agents", [Journal] = "Journal",
        [CreatureDatabase] = "Creature Galleries", [Users] = "Users",
    };

    static readonly Dictionary<string, InstallDirs> cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders of the install in <paramref name="installDir"/> (the folder holding machine.cfg), read once.</summary>
    public static InstallDirs For(string installDir)
    {
        string key = Path.GetFullPath(installDir);
        lock (cache)
        {
            if (!cache.TryGetValue(key, out var d)) cache[key] = d = new InstallDirs(key);
            return d;
        }
    }

    readonly Configurator cfg;

    /// <summary>"Main Directory", made absolute.</summary>
    public string Main { get; }

    InstallDirs(string installDir)
    {
        cfg = new Configurator(Path.Combine(installDir, "machine.cfg"));
        Main = Path.GetFullPath(Path.Combine(installDir, cfg.Get("Main Directory") ?? ""));
    }

    /// <summary>The main folder for a key such as <see cref="Images"/>.</summary>
    public string this[string key] => Path.GetFullPath(Path.Combine(Main, cfg.Get(key) ?? defaults[key]));

    /// <summary>The main folder for a key, then its auxiliary ones.</summary>
    public IEnumerable<string> All(string key) => Aux(key).Prepend(this[key]);

    /// <summary>The auxiliary folders for a key, "Auxiliary 1 ..." onwards until one is missing; full paths without the
    /// trailing separator machine.cfg gives them.</summary>
    public IEnumerable<string> Aux(string key)
    {
        for (int i = 1; cfg.Get($"Auxiliary {i} {key}") is { } aux; i++)
            yield return Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(Main, aux)));
    }
}
