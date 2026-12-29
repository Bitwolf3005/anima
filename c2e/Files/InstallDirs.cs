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
        Main = Resolve(installDir, cfg.Get("Main Directory") ?? "");
    }

    /// <summary>The main folder for a key such as <see cref="Images"/>.</summary>
    public string this[string key] => Resolve(Main, cfg.Get(key) ?? defaults[key]);

    /// <summary>The main folder for a key, then its auxiliary ones.</summary>
    public IEnumerable<string> All(string key) => Aux(key).Prepend(this[key]);

    /// <summary>The auxiliary folders for a key, "Auxiliary 1 ..." onwards until one is missing; full paths without the
    /// trailing separator machine.cfg gives them.</summary>
    public IEnumerable<string> Aux(string key)
    {
        for (int i = 1; cfg.Get($"Auxiliary {i} {key}") is { } aux; i++)
            yield return Path.TrimEndingDirectorySeparator(Resolve(Main, aux));
    }

    /// <summary>A machine.cfg folder <paramref name="value"/> relative to <paramref name="baseDir"/>, made absolute. The
    /// values are Windows paths ("..\Creatures 3\Images\", "E:\...\Creatures 3\Images\"); off Windows the
    /// separators are turned round, each segment is matched without regard to case, and a drive path is looked for
    /// where Wine puts it (Z: is the root, C: the "drive_c" folder above the install) and, failing that, by its last two
    /// segments in the main folder's parent (the Creatures 3 folder next to Docking Station).</summary>
    static string Resolve(string baseDir, string value)
    {
        if (OperatingSystem.IsWindows()) return Path.GetFullPath(Path.Combine(baseDir, value));
        string v = value.Replace('\\', '/');
        if (v.Length >= 2 && v[1] == ':' && char.IsAsciiLetter(v[0]))
        {
            var parts = v[2..].Split('/', StringSplitOptions.RemoveEmptyEntries);
            string rest = string.Join('/', parts);
            string? root = char.ToUpperInvariant(v[0]) switch
            {
                'Z' => "/",
                'C' => Ancestor(baseDir, "drive_c"),
                _ => null,
            };
            if (root != null && Segments(root, rest) is { } wine && Directory.Exists(wine)) return wine;
            string beside = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(baseDir)) ?? "/";
            return Segments(beside, string.Join('/', parts.TakeLast(2))) ?? Path.GetFullPath("/" + rest);
        }
        return Segments(baseDir, v) ?? Path.GetFullPath(Path.Combine(baseDir, v));
    }

    /// <summary><paramref name="rel"/> under <paramref name="dir"/>, "." and ".." applied and the other segments
    /// matched without regard to case; null where a segment is missing.</summary>
    static string? Segments(string dir, string rel)
    {
        string at = Path.GetFullPath(dir);
        foreach (var part in rel.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..") { at = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(at)) ?? at; continue; }
            if (FileCase.Directory(at, part) is not { } next) return null;
            at = next;
        }
        return at;
    }

    /// <summary>The nearest folder above <paramref name="dir"/> named <paramref name="name"/> (any case); null if none.</summary>
    static string? Ancestor(string dir, string name)
    {
        for (var d = new DirectoryInfo(Path.GetFullPath(dir)); d != null; d = d.Parent)
            if (d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return d.FullName;
        return null;
    }
}
