using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>Writes the world as a DS save folder (built by <see cref="WorldSave"/>).</summary>
public static class SaveBuild
{
    /// <summary>SAVE: writes the world as the C2E save in its world folder, the previous file kept as
    /// <c>.bak</c>. The file that is there is the template (<see cref="World"/>): the save the world was loaded from, or
    /// the one written by the last SAVE. False, with nothing written: no C2E save there to build from.</summary>
    public static bool SaveTo(C2EWorld w, string folder)
    {
        string path = Path.Combine(folder, SaveImport.SaveFileName);
        if (w.SaveKept.Length == 0 || !File.Exists(path)) return false;
        var scripts = new SaveScripts();
        var save = WorldSave.World(w, Template(path), scripts);
        var empty = scripts.Unfilled.ToList();
        if (empty.Count > 0)
            throw new InvalidDataException("records pointed at but never filled: " + string.Join(", ", empty));
        var archive = save.Serialize();
        var back = SaveFile.Parse(save.Header, archive, "built save");      // never replace a save with an unreadable one
        WriteGenomes(w, Directory.CreateDirectory(Path.Combine(folder, "Genetics")).FullName);
        SaveFile.Write(path + ".tmp", save.Header, archive);
        File.Copy(path, path + ".bak", true);
        File.Move(path + ".tmp", path, true);
        lock (cacheLock) cache = (Path.GetFullPath(path), Stamp(path), back);
        return true;
    }

    // The save read back after the last write is the next save's template, as the file on disk would be, so a world
    // that saves often (on a tablet each step takes seconds) does not read and parse it again. The build only copies
    // from its template.
    static readonly object cacheLock = new();
    static (string Path, (DateTime, long) Stamp, SaveFile Save)? cache;

    static (DateTime, long) Stamp(string path) { var f = new FileInfo(path); return (f.LastWriteTimeUtc, f.Length); }

    static SaveFile Template(string path)
    {
        lock (cacheLock)
            if (cache is { } c && c.Path == Path.GetFullPath(path) && c.Stamp == Stamp(path)) return c.Save;
        return SaveFile.Load(path);
    }

    /// <summary>The genomes a load reads from Genetics: those of eggs and creatures. Files already there stay.</summary>
    public static void WriteGenomes(C2EWorld w, string dir)
    {
        void Write(string moniker, byte[] genome)
        {
            var file = Path.Combine(dir, moniker + ".gen");
            if (!File.Exists(file)) File.WriteAllBytes(file, genome);
        }
        foreach (var a in w.Agents)
            if (!a.Garbage && a.Egg is { Genome: not null } egg) Write(egg.Moniker, egg.Genome);
        // not the dead and removed: their files are on their way to the attic
        foreach (var c in w.Creatures.Values)
            if (w.Get(c.State.Self) is { Garbage: false }) Write(c.State.Moniker, c.GenomeData);
    }
}
