using System.Text;
using Anima.C2E.Caos;
using Anima.C2E.Files;

namespace Anima.C2E.Game;

/// <summary>
/// `--bootstrap all`: every DS bootstrap file on a DS map world, in the engine's order (the folders
/// sorted, then <see cref="CosFile.FolderFiles"/>). A file whose event script doesn't compile or whose install
/// script fails stops there, as after the engine's error dialog, and the next file runs; what it made so far
/// stays ("010 Docking Station/!map.cos" stops at its first map command: the map is already loaded from
/// maps/*.json). The coverage report says, per installed
/// script, how often it ran, its run errors, and which never ran.
/// </summary>
public static class Bootstrap
{
    public sealed record FileResult(string Folder, string File, string Status, int Scripts);

    /// <summary>Runs the bootstrap on <paramref name="w"/> (a DS map world). The map's own CA sources, which
    /// that <see cref="SaveExport"/> took from a save's emitting agents, are removed first so that the scripts make them.</summary>
    public static List<FileResult> Install(C2EWorld w, string installDir, string? bootDir = null)
    {
        if (!w.HasMap) throw new InvalidOperationException("--bootstrap all needs a DS map world (--map)");
        foreach (var e in w.Agents.Where(a => a.Kind == Kind.Emitter && !a.Garbage).ToList()) w.Kill(e);
        var caos = w.Caos ??= new C2ECaos(w, installDir);
        var cw = caos.World;
        // an undocked DS world: DS world switcher.cos sets this to 1 before `load wrld` (0 = docked with C3, which makes
        // the C3 bacteria, doors, incubator and umbilical half; the engine never sets it itself).
        cw.Eame.TryAdd("engine_no_auxiliary_bootstrap_1", global::Anima.C2E.Caos.CaosVar.Of(1));   // the switcher's choice wins
        var auxDirs = AuxDirs(installDir, bootDir);
        if (bootDir != null) caos.Files.ExtraImagesDir = Path.Combine(Path.GetDirectoryName(bootDir.TrimEnd('\\', '/'))!, "Images");   // C3's own sprites
        if (bootDir != null && cw.Catalogue is { } cat
            && Path.Combine(Path.GetDirectoryName(bootDir.TrimEnd('\\', '/'))!, "Catalogue") is { } c3cat && Directory.Exists(c3cat))
            foreach (var (tag, lines) in global::Anima.C2E.Files.CatalogueFile.Load(c3cat)) cat.TryAdd(tag, lines);   // C3-only tags (Materia Medica...); DS's win
        // World::Load, no save: "000 Switcher" counts as installed (it is the Startup world's), the rest is new
        w.InstalledFolders.Clear();
        w.InstalledFolders.Add("000 Switcher");
        Array.Fill(w.NoAuxBootstrap, -1);
        var results = InstallNewFolders(w, auxDirs);
        w.WorldLoaded();   // World::Load: event 128 after the new world's scripts
        return results;
    }

    /// <summary>World::Load, no save, name "Startup": only "000 Switcher" runs (the splash map and the world
    /// switcher agent), then event 128.</summary>
    public static List<FileResult> InstallStartup(C2EWorld w, string installDir)
    {
        foreach (var e in w.Agents.Where(a => a.Kind == Kind.Emitter && !a.Garbage).ToList()) w.Kill(e);
        w.Caos ??= new C2ECaos(w, installDir);
        var results = new List<FileResult>();
        RunFolder(w, Path.Combine(InstallDirs.For(installDir)[InstallDirs.BootstrapDir], "000 Switcher"), true, results);
        w.WorldLoaded();
        return results;
    }

    static void RunFolder(C2EWorld w, string dir, bool install, List<FileResult> results)
    {
        var cw = w.Caos!.World;
        string folder = Path.GetFileName(dir);
        foreach (string path in CosFile.FolderFiles(dir))
        {
            w.Progress?.Step();   // one per file, before it runs (LoadCosFiles @0055ADC0)
            string name = Path.GetFileName(path);
            int before = cw.Scriptorium.Count;
            var log = new StringBuilder();
            bool ok;
            try { ok = CosInstaller.Inject(cw, path, install: install, log: log); }
            catch (Exception x) when (x is CaosException or InvalidDataException) { ok = false; log.AppendLine(x.Message); }
            w.MapEditor.SyncIfDirty();   // map commands edited the builder (MAPK/ADDM/ADDR...)
            var lines = log.ToString().Split('\n').Select(l => l.Trim()).ToList();
            string first = lines.FirstOrDefault(l => l.StartsWith(name + ":") && l.Contains("error")) ?? lines.FirstOrDefault(l => l.Contains("run error")) ?? lines.FirstOrDefault(l => l.StartsWith(name + ":")) ?? log.ToString().Trim();
            results.Add(new(folder, name, ok ? "ran" : "stopped: " + Short(first.StartsWith(name + ": ") ? first[(name.Length + 2)..] : first), cw.Scriptorium.Count - before));
        }
    }

    /// <summary>The engine's bootstrap directories (DirectoryManager's aux dirs of type 8): 0 = DS, 1 = C3 (machine.cfg's
    /// "Auxiliary 1 Bootstrap Directory") if it is there. <paramref name="bootDir"/> (--bootstrap c3) is a C3 install's only one.</summary>
    public static List<string> AuxDirs(string installDir, string? bootDir = null)
    {
        if (bootDir != null) return [bootDir];
        var d = InstallDirs.For(installDir);
        return [d[InstallDirs.BootstrapDir], .. d.Aux(InstallDirs.BootstrapDir).Where(Directory.Exists)];
    }

    /// <summary>The check on loading a saved world (World::Read runs it, before event 128). A world that never recorded
    /// its folders (a map world without the bootstrap, an old export) is left alone. magic.cos in the world's folder
    /// (here: beside the save file) is run and deleted.</summary>
    public static List<FileResult> CheckNewFolders(C2EWorld w, string installDir, string? worldDir = null)
    {
        if (w.Caos == null || w.InstalledFolders.Count == 0) return [];
        var results = InstallNewFolders(w, AuxDirs(installDir));
        if (worldDir != null && Path.Combine(worldDir, "magic.cos") is var magic && System.IO.File.Exists(magic))
        {
            var log = new StringBuilder();
            bool ok;
            try { ok = CosInstaller.Inject(w.Caos!.World, magic, log: log); }
            catch (Exception x) when (x is CaosException or InvalidDataException) { ok = false; log.AppendLine(x.Message); }
            w.MapEditor.SyncIfDirty();
            System.IO.File.Delete(magic);
            results.Add(new("", "magic.cos", ok ? "ran" : "stopped: " + Short(log.ToString().Trim()), 0));
        }
        return results;
    }

    /// <summary>World::CheckForNewNewlyInstalledProductsOrAddOns @005213E0 and CosInstaller(vector) @0055A770: the
    /// folders of the world's bootstrap directories that it has not recorded are new; from the first new one on, every
    /// folder of every directory (excluded ones too) loads in name order, new ones with their install scripts, the
    /// others event scripts only (so later folders still override).</summary>
    static List<FileResult> InstallNewFolders(C2EWorld w, List<string> auxDirs)
    {
        var cw = w.Caos!.World;
        static IEnumerable<string> Names(string dir) =>
            global::Anima.C2E.Files.DirList.Dirs(dir).Select(d => Path.GetFileName(d)!).Where(n => n[0] != '.');
        var fresh = new SortedSet<string>(StringComparer.Ordinal);
        for (int n = 0; n < auxDirs.Count; n++)
        {
            if (w.NoAuxBootstrap[n] < 0)   // <world>\engine_no_auxiliary_bootstrap_N, written once from the EAME variable
                w.NoAuxBootstrap[n] = cw.Eame.TryGetValue($"engine_no_auxiliary_bootstrap_{n}", out var v) ? v.Int : 0;
            if (w.NoAuxBootstrap[n] == 0) fresh.UnionWith(Names(auxDirs[n]).Except(w.InstalledFolders, StringComparer.Ordinal));
        }
        var results = new List<FileResult>();
        if (fresh.Count == 0) return results;
        // the engine drops the first of all the names ("000 Switcher")
        var all = auxDirs.SelectMany(Names).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Skip(1);
        var run = all.SkipWhile(f => f != fresh.Min).ToList();
        w.Progress?.Start(false, run.Sum(folder => CosFile.FolderFiles(auxDirs.Select(d => Path.Combine(d, folder)).First(Directory.Exists)).Count()));
        foreach (string folder in run)
        {
            bool install = fresh.Contains(folder);
            RunFolder(w, auxDirs.Select(d => Path.Combine(d, folder)).First(Directory.Exists), install, results);
        }
        w.Progress?.End();
        w.InstalledFolders.AddRange(fresh);
        w.InstalledFolders.Sort(StringComparer.Ordinal);
        return results;
    }

    static string Short(string s) => s.Length <= 120 ? s : s[..117] + "...";

    /// <summary>The coverage report: the files, then per installed classifier its events as
    /// event:runs[/errors 'first error'], "never" for those that never ran.</summary>
    public static (string Summary, string Full) Report(C2EWorld w, List<FileResult> files)
    {
        var cw = w.Caos!.World;
        var o = new StringBuilder();
        o.AppendLine("files:");
        foreach (var f in files) o.AppendLine($"  {f.Folder}/{f.File}: {f.Status}{(f.Scripts > 0 ? $" (+{f.Scripts} scripts)" : "")}");
        int ran = 0, never = 0, erred = 0;
        o.AppendLine("scripts (event:runs[/errors 'first']):");
        foreach (var g in cw.Scriptorium.All.GroupBy(m => (m.Family, m.Genus, m.Species)).OrderBy(g => g.Key))
        {
            var parts = new List<string>();
            foreach (var m in g.OrderBy(m => m.Event))
            {
                var t = cw.TallyOf(m.Family, m.Genus, m.Species, m.Event);
                if (t == null || t.Runs == 0) { never++; parts.Add($"{m.Event}:never"); continue; }
                ran++;
                if (t.Errors > 0) erred++;
                parts.Add(t.Errors > 0 ? $"{m.Event}:{t.Runs}/{t.Errors} '{t.First}'" : $"{m.Event}:{t.Runs}");
            }
            int live = w.Agents.Count(a => !a.Garbage && a.Family == g.Key.Family && a.Genus == g.Key.Genus && a.Species == g.Key.Species);
            o.AppendLine($"  {g.Key.Family} {g.Key.Genus} {g.Key.Species} (×{live}): {string.Join(", ", parts)}");
        }
        var stops = files.Where(f => f.Status.StartsWith("stopped")).ToList();
        string summary = $"bootstrap: {files.Count(f => f.Status == "ran")} files ran, {stops.Count} stopped; " +
                         $"{cw.Scriptorium.Count} scripts: {ran} ran " +
                         $"({erred} with run errors), {never} never ran; " +
                         $"{w.Rooms.Count} rooms, {w.Rooms.Count(r => r.Ca.Any(c => c != 0))} with non-zero CA";
        return (summary, summary + Environment.NewLine + o);
    }
}
