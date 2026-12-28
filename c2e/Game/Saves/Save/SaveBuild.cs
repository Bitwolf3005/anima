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
        var save = WorldSave.World(w, SaveFile.Load(path), scripts);
        var empty = scripts.Unfilled.ToList();
        if (empty.Count > 0)
            throw new InvalidDataException("records pointed at but never filled: " + string.Join(", ", empty));
        SaveFile.Parse(save.Header, save.Serialize(), "built save");      // never replace a save with an unreadable one
        WriteGenomes(w, Directory.CreateDirectory(Path.Combine(folder, "Genetics")).FullName);
        save.Save(path + ".tmp");
        File.Copy(path, path + ".bak", true);
        File.Move(path + ".tmp", path, true);
        return true;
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
