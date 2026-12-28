namespace Anima.C2E.Files;

/// <summary>
/// The engine's PrayManager chunk index, as far as the PRAY r-values DS scripts reach offline use it.
/// Directories: App::AddBasicPrayDirectories @00557280 adds every aux dir of DirectoryManager type 11 (Resource Files,
/// "My Agents") then type 10 (Exported Creatures, "My Creatures"), main dir first, aux ones from machine.cfg.
/// Extensions: catalogue tag "Pray System File Extensions" (App::InitLocalisation @0054F210). RescanFolders @0056E800
/// lists "*.ext" per dir and extension, sorts the names and refills the cache only if the list changed;
/// AddFile @0056EB10 indexes chunk headers only (type, name). GetChunks @005709A0 = names of chunks whose type equals
/// the argument exactly. Per dir and extension FileLocaliser keeps one file per stem (English). Not modelled: catalogue
/// "pray allow chunks <ext>" (no shipped catalogue has it, so every chunk type is allowed), the warp-in dir (added by App::NotifyNewNickname, online only), chunk data (read on first use by the engine).
/// </summary>
public sealed class PrayManager
{
    readonly List<string> dirs = new();
    readonly List<string> extensions = new();
    List<string> files = new();
    /// <summary>Chunk name → header, in name order (the engine's map is keyed by name).</summary>
    readonly SortedDictionary<string, ChunkInfo> chunks = new(StringComparer.Ordinal);
    readonly record struct ChunkInfo(string Type, string File, long DataPos, int Stored, int Size, uint Flags);
    bool scanned;

    /// <summary>DirectoryManager's genetics dirs (type 3) from machine.cfg, main then aux (GENE LOAD).</summary>
    public readonly List<string> GeneticsDirs = new();

    readonly List<string?> mainDirs = new();
    /// <summary>The main directory of a kind: 0 = Resource Files (My Agents), 1 = Exported Creatures (My Creatures).</summary>
    public string? MainDir(int kind) => kind < mainDirs.Count ? mainDirs[kind] : null;

    public PrayManager(string installDir, IEnumerable<string> extensions)
    {
        this.extensions.AddRange(extensions);
        var d = InstallDirs.For(installDir);
        foreach (var kind in new[] { InstallDirs.ResourceFiles, InstallDirs.ExportedCreatures })
        {
            dirs.Add(d[kind]);
            mainDirs.Add(dirs[^1]);
            dirs.AddRange(d.Aux(kind));
        }
        GeneticsDirs.Add(d[InstallDirs.Genetics]);
        GeneticsDirs.AddRange(d.Aux(InstallDirs.Genetics));
    }

    /// <summary>PrayManager::RescanFolders @0056E800 (PRAY REFR; also at start, InitLocalisation).</summary>
    public void Rescan()
    {
        var list = new List<string>();
        foreach (var dir in dirs)
            foreach (var ext in extensions)
                if (Directory.Exists(dir)) list.AddRange(LocaliseDirContents(dir, ext));
        list.Sort(StringComparer.Ordinal);
        scanned = true;
        if (list.SequenceEqual(files)) return;
        files = list;
        chunks.Clear();                          // InternalRefillCache @0056E6D0 (also GarbageCollect(true))
        loaded.Clear();
        made.Clear();
        foreach (var f in files) AddFile(f);
        firstFiles ??= new HashSet<string>(files);
        foreach (var (n, c) in chunks) if (!firstFiles.Contains(c.File)) made.Add(n);
    }

    /// <summary>The engine's language (FileLocaliser primary/secondary); DS English.</summary>
    const string LangPrimary = "en", LangSecondary = "";

    /// <summary>FileLocaliser::LocaliseDirContents @00548490: one file per (stem, ext), the best for the language.
    /// GetFileList @00548FA0 splits each "*.ext" name at its first '-' into stem and language ("de", "en-gb" → primary,
    /// secondary: GetLangPrimary/Secondary @00548BA0/@00548C30); LocaliseFilename @005487A0 → FindBestFile @00549470.</summary>
    static IEnumerable<string> LocaliseDirContents(string dir, string ext)
    {
        var infos = Directory.GetFiles(dir, "*." + ext).Select(f =>
        {
            string name = Path.GetFileNameWithoutExtension(f), stem = name, pri = "", sec = "";
            int dash = name.IndexOf('-');
            if (dash >= 0)
            {
                stem = name[..dash];
                string lang = name[(dash + 1)..];
                int d2 = lang.IndexOf('-');
                pri = d2 < 0 ? lang : lang[..d2];
                sec = d2 < 0 ? "" : lang[(d2 + 1)..];
            }
            return (path: f, stem, pri, sec, ext: Path.GetExtension(f));
        }).ToList();
        var seen = new HashSet<string>();
        foreach (var i in infos)
        {
            if (!seen.Add(i.stem + i.ext)) continue;
            var same = infos.Where(x => x.stem == i.stem && x.ext == i.ext).ToList();
            var best = same.FirstOrDefault(x => x.pri == LangPrimary && x.sec == LangSecondary);
            if (best.path == null) best = same.FirstOrDefault(x => x.pri == LangPrimary && x.sec == "");
            if (best.path == null) best = same.FirstOrDefault(x => x.pri == "" && x.sec == "");
            if (best.path == null) best = same.FirstOrDefault(x => x.pri == "EN" && x.sec == "");
            if (best.path == null) best = same.FirstOrDefault(x => x.pri == "EN");
            if (best.path == null) best = same[0];
            yield return best.path;
        }
    }

    void AddFile(string path)
    {
        byte[] data;
        try { data = File.ReadAllBytes(path); } catch (IOException) { return; }
        // AddFile's merge overwrites: a later file wins a duplicate name
        foreach (var c in PrayFile.Index(data))
            chunks[c.Name] = new ChunkInfo(c.Type, path, c.DataPos, c.Stored, c.Size, c.Flags);
    }

    /// <summary>PrayManager::GetChunks @005709A0: names of the chunks of this type, in name order.</summary>
    public List<string> GetChunks(string type)
    {
        if (!scanned) Rescan();
        return chunks.Where(c => c.Value.Type == type).Select(c => c.Key).ToList();
    }

    /// <summary>PrayManager::CheckChunk @0056F620 (PRAY TEST): 0 for a chunk the index does not know. A known one gives 2
    /// (live DS 2026-12-13: 2 for known chunks, 0 for unknown; the int is stack residue in AddFile's disassembly, so 3 was a guess).
    /// 1 when the name is in the loaded-chunk cache (the map at +0x30, checked first).</summary>
    public int Test(string name)
    {
        if (!scanned) Rescan();
        if (loaded.ContainsKey(name)) return 1;
        return chunks.ContainsKey(name) ? (made.Contains(name) ? 3 : 2) : 0;
    }

    /// <summary>Live DS: PRAY TEST gives 2 for chunks of the files present at the first scan and 3 for those of files
    /// that appeared later (a PRAY MAKE output after PRAY REFR). Right after PRAY MAKE, before a REFR, DS gave 3 once and 0 once,
    /// so the DS refresh timing is not modelled: ours rescans in MAKE.</summary>
    readonly HashSet<string> made = new(StringComparer.Ordinal);
    HashSet<string>? firstFiles;

    /// <summary>The loaded-chunk cache (PrayManager +0x30, name → PrayChunkPtr): GetChunk @0056F9E0 inserts a chunk it had to
    /// read; InternalRefillCache @0056E6D0 (a rescan that found a different file list) and GarbageCollect(true) empty it.</summary>
    readonly Dictionary<string, byte[]> loaded = new(StringComparer.Ordinal);

    /// <summary>PRAY GARB flag → GarbageCollect @0056E5C0: true erases every loaded chunk; false only those whose reference
    /// count is 1 (the cache's own). Our callers keep no chunk past their call, so both empty the cache; revisit when INJT/IMPO
    /// (which hold a PrayChunkPtr while they work) are ported.</summary>
    public void GarbageCollect(bool all) => loaded.Clear();

    /// <summary>InitLocalisation's "Pray System File Extensions" step, before its RescanFolders.</summary>
    public void SetExtensions(IEnumerable<string> ext) { extensions.Clear(); extensions.AddRange(ext); }

    /// <summary>GetChunkParentFile: the file holding the chunk (null for an unknown one).</summary>
    public string? ChunkFile(string name)
    {
        if (!scanned) Rescan();
        return chunks.TryGetValue(name, out var c) ? c.File : null;
    }

    /// <summary>PRAY KILL @0056D8D0: false for an unknown chunk (CheckChunk 0); else DeleteFile on the chunk's parent file
    /// (GetChunkParentFile), RescanFolders, true. The whole file goes, every chunk in it.</summary>
    public bool Kill(string name)
    {
        if (Test(name) == 0) return false;
        try { File.Delete(chunks[name].File); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Rescan();
        return true;
    }

    /// <summary>PrayManager::GetChunk @0056F9E0: the chunk's data (zlib-inflated when flag bit 0 is set); null when unknown
    /// (the engine throws a PrayException, "Chunk not found in PrayManager::GetChunk").</summary>
    public byte[]? GetChunkData(string name)
    {
        if (!scanned) Rescan();
        if (loaded.TryGetValue(name, out var cached)) return cached;
        if (!chunks.TryGetValue(name, out var c)) return null;
        using var f = File.OpenRead(c.File);
        f.Seek(c.DataPos, SeekOrigin.Begin);
        var raw = new byte[c.Stored];
        f.ReadExactly(raw);
        return loaded[name] = PrayFile.Unpack(raw, c.Flags, c.Size);
    }

    /// <summary>A chunk read as a tag block (<see cref="PrayFile.Tags"/>); null when unknown. FindInt / FindString
    /// (PRAY AGTI / AGTS) give the default for a missing tag.</summary>
    public (Dictionary<string, int> ints, Dictionary<string, string> strings)? Tags(string name) =>
        GetChunkData(name) is { } d ? PrayFile.Tags(d) : null;

    /// <summary>Where PRAY FILE puts files of category 2 (Images): ours, not the game install's (the engine writes into the
    /// directory of the app id). Sprite lookups search it first.</summary>
    public static readonly string InstallImagesDir = Path.Combine(Path.GetTempPath(), "creatures-terrarium-pray", "Images");

    /// <summary>PrayHandlers::InstallFile @00567E70 as far as category 2 goes: false (PRAY FILE 1) for an unknown chunk;
    /// true if the file is already in Images (the game's or ours) or the chunk is written out. Other categories
    /// (and the .bmp "hed" companion of category 2) are not ported: they only report whether the chunk exists.</summary>
    public bool InstallFile(string name, int appId, bool install, string gameImagesDir, string? extraImagesDir = null)
    {
        if (appId < 0) return false;
        bool known = Test(name) != 0;
        if (appId != 2)
        {
            // the file may already be in the folder of its category (DS's own, or C3's beside it); only the chunk case is ported otherwise
            string? sub = appId switch { 1 => "Sounds", 3 => "Genetics", 4 => "Backgrounds", 5 => "Catalogue", 6 => "Bootstrap", 7 => "Body Data",
                10 => "Creature Galleries", 11 => "My Creatures", _ => null };
            if (sub != null)
                foreach (var images in new[] { gameImagesDir, extraImagesDir })
                    if (images != null && File.Exists(Path.Combine(Path.GetDirectoryName(images)!, sub, name.ToLowerInvariant()))) return true;
            return known;
        }
        string safe = name.ToLowerInvariant();
        bool exists = File.Exists(Path.Combine(gameImagesDir, safe)) || (extraImagesDir != null && File.Exists(Path.Combine(extraImagesDir, safe))) || File.Exists(Path.Combine(InstallImagesDir, safe));
        if (!install) return known || exists;
        if (exists) return true;
        if (!known) return false;
        Directory.CreateDirectory(InstallImagesDir);
        File.WriteAllBytes(Path.Combine(InstallImagesDir, safe), GetChunkData(name)!);
        return true;
    }

    /// <summary>PrayHandlers::DependencyHelper @00568980 (PRAY DEPS): 0 when every dependency is there; -1 no "Agent Type", -2 no
    /// "Dependency Count"; for dependency i (from 0): -3-i no name, -(2n+3)-i no category, 2n+1+i bad category, i+1 not
    /// installable. null for an unknown chunk (GetChunk throws).</summary>
    public int? Dependencies(string chunk, bool install, string gameImagesDir, string? extraImagesDir = null)
    {
        if (Tags(chunk) is not { } t) return null;
        if (!t.ints.ContainsKey("Agent Type")) return -1;
        if (!t.ints.TryGetValue("Dependency Count", out int n)) return -2;
        var list = new List<(string, int)>();
        for (int i = 0; i < n; i++)
        {
            if (!t.strings.TryGetValue($"Dependency {i + 1}", out var name)) return -3 - i;
            if (!t.ints.TryGetValue($"Dependency Category {i + 1}", out int cat)) return -(2 * n + 3) - i;
            if (AppIdOf(cat) < 0) return 2 * n + 1 + i;
            list.Add((name, cat));
        }
        for (int i = 0; i < list.Count; i++)
            if (!InstallFile(list[i].Item1, list[i].Item2, install, gameImagesDir, extraImagesDir)) return i + 1;
        return 0;
    }

    /// <summary>PrayHandlers::ConvertCategoryToAppId @00567B10.</summary>
    public static int AppIdOf(int category) => category is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 10 or 11 ? category : -1;
}
