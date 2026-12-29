namespace Anima.C2E.Files;

/// <summary>The game's folder as the engine sees it: machine.cfg facts, the catalogue, sprites, the PRAY
/// chunk index, My Worlds, and the world's own files (genomes, photos, attic). No scripting: a scripting layer reads
/// these through the world's <see cref="C2EWorld.Files"/>.</summary>
public sealed class GameFiles : IGameFiles
{
    readonly C2EWorld w;
    readonly string imagesDir;
    /// <summary>The install folder it was made from.</summary>
    public string InstallDir { get; }
    /// <summary>The install's folders from machine.cfg.</summary>
    public InstallDirs Dirs { get; }
    /// <summary>A second sprite folder searched after DS's (the C3 install's Images for --bootstrap c3).</summary>
    public string? ExtraImagesDir;
    /// <summary>machine.cfg "Game Name" (App::GetGameName @0041D280), or null.</summary>
    public readonly string? GameName;
    /// <summary>engine-netbabel.dll is beside the engine.</summary>
    public readonly bool HasNetBabel;
    /// <summary>The catalogue (DS's, then C3's tags DS lacks), or null without a Catalogue folder.</summary>
    public Dictionary<string, List<string>>? Catalogue { get; }
    /// <summary>My Worlds: the switcher's world list and journal files.</summary>
    public readonly WorldList Worlds = new();
    /// <summary>The PRAY chunk index (My Agents, My Creatures).</summary>
    public readonly PrayManager Pray;
    readonly Dictionary<string, SpriteFile.Frame[]> sprites = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The genome files of the headless egg layers: every <c>*.gen</c> in the Genetics folder
    /// that is not a creature's own (those are named by moniker, "001-name-..."). The readable
    /// name is the EGGS agent's ("norn.bondi.48" -> "Bondi Norn").</summary>
    public static List<GenomeFile> EggGenomes(string? dir)
    {
        var l = new List<GenomeFile>();
        if (dir == null || !Directory.Exists(dir)) return l;
        foreach (string f in FileCase.GetFiles(dir, "*.gen").Select(Path.GetFileName).Order()!)
        {
            if (f.Length > 3 && char.IsDigit(f[0]) && f[3] == '-') continue;
            string[] p = f[..^4].Split('.');
            string genus = p[0] switch { "norn" => "Norn", "gren" => "Grendel", "ettn" => "Ettin", "geat" => "Geat", _ => p[0] };
            string breed = p.Length > 1 && p[1].Length > 0 ? char.ToUpperInvariant(p[1][0]) + p[1][1..] : "";
            l.Add(new GenomeFile(f, (breed + " " + genus).Trim()));
        }
        return l;
    }
    public record GenomeFile(string file, string name);

    /// <param name="installDir">The "Docking Station" folder: machine.cfg, Catalogue, Images.</param>
    public GameFiles(C2EWorld w, string installDir)
    {
        this.w = w;
        InstallDir = installDir;
        Dirs = InstallDirs.For(installDir);
        imagesDir = Dirs[InstallDirs.Images];
        if (Path.Combine(installDir, "machine.cfg") is var cfg && File.Exists(cfg))
            foreach (var line in File.ReadLines(cfg))
                if (System.Text.RegularExpressions.Regex.Match(line, "^\"Game Name\"\\s+\"(.*)\"") is { Success: true } gm) GameName = gm.Groups[1].Value;
        HasNetBabel = File.Exists(Path.Combine(installDir, "engine-netbabel.dll"));
        ExtraImagesDir = Dirs.Aux(InstallDirs.Images).FirstOrDefault(Directory.Exists);   // a docked C3: its sprites count for PRAY dependencies
        if (Directory.Exists(Dirs[InstallDirs.Catalogue])) Catalogue = [];
        LoadCatalogue();
        Pray = new PrayManager(installDir, PrayExtensions);
    }

    /// <summary>The catalogue part of App::InitLocalisation @0054F210: the main dir, then the auxiliary ones (DS docked loads
    /// C3's, machine.cfg "Auxiliary 1 Catalogue Directory"; DS's tags win). Refills the one dictionary in place, so the
    /// world's and the compiler's references stay valid.</summary>
    void LoadCatalogue()
    {
        if (Catalogue is not { } cat) return;
        cat.Clear();
        foreach (var (tag, lines) in CatalogueFile.Load(Dirs[InstallDirs.Catalogue])) cat[tag] = lines;
        foreach (var aux in Dirs.Aux(InstallDirs.Catalogue).Where(Directory.Exists))
            foreach (var (tag, lines) in CatalogueFile.Load(aux)) cat.TryAdd(tag, lines);
    }

    List<string> PrayExtensions => Catalogue?.GetValueOrDefault("Pray System File Extensions")
                                   ?? ["creature", "agent", "agents", "blueprint", "family"];

    /// <summary>REAF @0046A3F0 → App::InitLocalisation @0054F210: reread the catalogues, take the PRAY extensions again,
    /// then PrayManager::GarbageCollect(true) and RescanFolders. Its SensoryFaculty and Vocab steps reread tables that
    /// are fixed in our port (Agents.CategoryFor, SpeechCatalogue.English), so they have nothing to do here.</summary>
    public void ReloadCatalogue()
    {
        LoadCatalogue();
        Pray.SetExtensions(PrayExtensions);
        Pray.GarbageCollect(true);
        Pray.Rescan();
    }

    string? WorldFolder => Worlds.Folder(w.WorldName ?? "");

    /// <summary>The world's own image directory (photos), or null without My Worlds.</summary>
    string? WorldImagesDir => WorldFolder is { } f ? Path.Combine(f, "Images") : null;

    /// <summary>The photo file of that name in the world's image directory, or null.</summary>
    public string? PhotoPath(string name) =>
        name.Length != 0 && name == Path.GetFileName(name) && WorldImagesDir is { } d ? FileCase.File(d, name + ".s16") : null;

    /// <summary>World files no longer used, as paths within the world folder: World::MarkFileForAttic's list, and the
    /// one the last save took from it. DS writes both into the world file; ours does not yet.</summary>
    readonly HashSet<string> atticFiles = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> atticNext = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>World::MarkFileForAttic @00522D90: only a file of the world's own folder is listed.</summary>
    public void MarkForAttic(string folder, string file)
    {
        if (file == Path.GetFileName(file) && WorldFolder is { } world &&
            File.Exists(Path.Combine(world, folder, file)))
            atticFiles.Add(Path.Combine(folder, file));
    }

    /// <summary>World::MarkFileCreated @00522E40: the file is off both lists.</summary>
    void MarkCreated(string folder, string file)
    {
        atticFiles.Remove(Path.Combine(folder, file));
        atticNext.Remove(Path.Combine(folder, file));
    }

    /// <summary>World::MoveFilesToAttic @00523530, after the world is written: the files the save before marked move
    /// to the world's Attic folder, the ones marked since wait for the next save.</summary>
    public void MoveFilesToAttic()
    {
        if (WorldFolder is { } world)
            foreach (var file in atticNext)
                if (Path.Combine(world, file) is var path && File.Exists(path))
                {
                    string attic = Path.Combine(world, "Attic");
                    Directory.CreateDirectory(attic);
                    File.Move(path, Path.Combine(attic, Path.GetFileName(file)), true);
                }
        atticNext.Clear();
        atticNext.UnionWith(atticFiles);
        atticFiles.Clear();
    }

    /// <summary>The world's own genetics directory, or null without My Worlds.</summary>
    public string? WorldGeneticsDir => WorldFolder is { } f ? Path.Combine(f, "Genetics") : null;

    public bool GenomeFileExists(string moniker) =>
        Pray.GeneticsDirs.Append(WorldGeneticsDir).Any(d => d != null && FileCase.File(d, moniker + ".gen") != null);

    /// <summary>A new genome's file, written as soon as the genome exists (GenomeStore::CrossoverFrom @00426010,
    /// IdenticalTwinFrom, CloneSlot, LoadEngineeredFile: Genome::WriteToFile @00424270, then MarkFileCreated).</summary>
    public void WriteGenome(string moniker, byte[] genome)
    {
        if (moniker.Length == 0 || moniker != Path.GetFileName(moniker) || WorldGeneticsDir is not { } dir) return;
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, moniker + ".gen"), genome);
        MarkCreated("Genetics", moniker + ".gen");
    }

    public void MarkGenomeForAttic(string moniker) => MarkForAttic("Genetics", moniker + ".gen");

    /// <summary>A one-frame RGB565 sprite file as CameraSprite::SaveAsSpriteFile @0057CF90 writes it (black is
    /// transparent when shown, as there).</summary>
    public void WritePhoto(string name, int width, int height, uint[] argb)
    {
        if (name.Length == 0 || name != Path.GetFileName(name) || WorldImagesDir is not { } dir) return;
        Directory.CreateDirectory(dir);
        SpriteFile.WriteRgb565(Path.Combine(dir, name + ".s16"), width, height,
            Array.ConvertAll(argb, c => (ushort)(c >> 8 & 0xF800 | c >> 5 & 0x07E0 | c >> 3 & 0x001F)));
        MarkCreated("Images", name + ".s16");
        sprites.Remove(name);
    }

    /// <summary>The sprite file of a gallery name (a world photo, else c16, else s16), or null.</summary>
    public string? SpritePath(string name) => PhotoPath(name) ??
        new[] { PrayManager.InstallImagesDir, ExtraImagesDir, imagesDir }.Where(d => d != null)
            .SelectMany(d => new[] { ".c16", ".s16" }.Select(e => FileCase.File(d!, name + e))).FirstOrDefault(p => p != null);

    /// <summary>A sound file (name with extension) as FilePath::GetFullPath @0054A470 finds it: the auxiliary Sounds folders
    /// first (a docked C3's), then the install's own; null if none.</summary>
    public string? SoundPath(string file) =>
        Dirs.Aux(InstallDirs.Sounds).Append(Dirs[InstallDirs.Sounds])
            .Select(d => FileCase.File(d, file)).FirstOrDefault(p => p != null);

    /// <summary>A bare file name, no folder part; dots are fine (C3's backgrounds are "norn3.0", "aqua2.6").</summary>
    static bool SafeName(string name) => name.Length > 0 && name != "." && name != ".." && name == Path.GetFileName(name);

    /// <summary>The .blk file of a background name: the install's Backgrounds, else an auxiliary one (a docked C3); null if none.</summary>
    public string? BackgroundPath(string name) =>
        !SafeName(name) ? null
        : Dirs.All(InstallDirs.Backgrounds)
            .Select(d => FileCase.File(d, name + ".blk")).FirstOrDefault(p => p != null);

    /// <summary>A metaroom background (<see cref="BlkFile"/>, by its name without extension) as raw RGBA, not cached;
    /// null if there is no such file.</summary>
    public (int W, int H, byte[] Rgba)? BackgroundPixels(string name)
    {
        string? file = BackgroundPath(name);
        if (file == null) return null;
        var (rgb565, tw, th, px) = BlkFile.Read(File.ReadAllBytes(file));
        const int T = BlkFile.Tile;
        int W = tw * T, H = th * T, p = 0;
        var rgba = new byte[W * H * 4];
        var id = new[] { 128, 128, 128, 128, 128 };
        for (int i = 0; i < px.Length / (T * T); i++)
        {
            int tx = i / th, ty = i % th;
            for (int y = 0; y < T; y++)
                for (int x = 0; x < T; x++, p++)
                {
                    var (r, g, b) = BodySprites.TintPixel(px[p], rgb565, id);
                    int o = ((ty * T + y) * W + tx * T + x) * 4;
                    rgba[o] = r; rgba[o + 1] = g; rgba[o + 2] = b; rgba[o + 3] = 255;
                }
        }
        return (W, H, rgba);
    }

    /// <summary>The images of a sprite file (c16, else s16), cached.</summary>
    public SpriteFile.Frame[] Sprite(string name)
    {
        if (sprites.TryGetValue(name, out var f)) return f;
        string? path = SpritePath(name);
        f = path == null ? [] : SpriteFile.Read(File.ReadAllBytes(path)).frames;
        return sprites[name] = f;
    }
}
