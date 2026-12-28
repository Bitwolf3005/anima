using System.Text.Json;
using System.Text.Json.Nodes;
using Anima.C2E.Caos;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Game;

/// <summary>PRAY IMPO: PrayHandlers::IntegerRV_PRAY_IMPO @00569990 → ImportHelper.
/// A creature file's chunks (tag chunk <c>name</c> = "moniker.TYPE", GLST <c>name.glist.creature</c>, CREA <c>name.creature</c>,
/// GENE <c>slot.TYPE.genetics</c>) become a live creature. With the session's <c>engine_clone_upon_import</c> (1 in DS, set by
/// the world switcher) or a history that does not reconcile, it is a clone: every genome slot gets a new moniker
/// (GenomeStore::ClonedEntirely @00427120) and a "cloned" event, the source a "clone source" one. Otherwise the history is
/// reconciled into the store and each slot gets an "imported" event. Not ported: warp imports (local_16), the creature's CAOS
/// machines (only its timer, OVs and name vars are restored), AgentManager::RegisterClone.</summary>
public static class PrayImport
{
    /// <summary>0 imported, 1 cloned, 2 a chunk is missing, 4 not a creature file. With <paramref name="doIt"/> false only
    /// whether it would be a clone (1) or not (0) is reported.</summary>
    public static int Import(C2EWorld w, C2ECaos h, string name, bool doIt, bool keep, out long created)
    {
        created = 0;
        var pray = h.Files.Pray;
        string creaName = name + ".creature", glstName = name + ".glist.creature";
        if (pray.Test(name) == 0 || pray.GetChunkData(creaName) is not { } creaB || pray.GetChunkData(glstName) is not { } glstB) return 2;
        SaveFile glst, crea;
        JsonObject j;
        try
        {
            glst = SaveFile.ParseHistoryArchive(glstB, glstName);
            crea = SaveFile.ParseObjectArchive(creaB, creaName);
            j = SaveExport.CreatureAgent(crea, 1);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidCastException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        { return 4; }
        string type = name[(name.IndexOf('.') + 1)..];
        var genomes = j["genomes"]!.AsArray().Select(g => g?.GetValue<string>() ?? "").ToList();
        if (genomes.Count == 0 || genomes[0].Length == 0 || glst.Histories == null) return 4;
        var incoming = new Dictionary<string, IncomingHistory>();
        foreach (var mon in genomes.Where(g => g.Length != 0))
        {
            if (!glst.Histories.TryGetValue(mon, out var hr) || hr is not SaveFile.Rec rec) return 4;
            incoming[mon] = IncomingHistory.Of(rec);
        }
        var genes = new Dictionary<string, byte[]>();
        foreach (var mon in genomes.Where(g => g.Length != 0))
            if (pray.GetChunkData(mon + "." + type + ".genetics") is { } gb) genes[mon] = gb;
        if (!genes.ContainsKey(genomes[0])) return 4;               // "One or more genetics files required"

        bool importable = incoming.All(p => w.ReconcileImportedHistory(p.Key, p.Value, false));
        // ImportHelper local_16: a ".warp" source file (World::WarpExtension) skips the engine_clone_upon_import switch (@00569BE0)
        // and logs event 0x11 (warp-imported) instead of 6
        bool warp = pray.ChunkFile(name) is { } wf && wf.EndsWith(".warp", StringComparison.Ordinal);
        bool clone = !importable || (!warp && h.World.Eame.TryGetValue("engine_clone_upon_import", out var ev) && ev.Int != 0);
        if (!doIt) return clone ? 1 : 0;

        // every GENE chunk goes to the genetics directory first (ImportHelper), clone or not
        string gdir = h.Files.WorldGeneticsDir ?? pray.GeneticsDirs[0];   // no My Worlds: the main directory
        Directory.CreateDirectory(gdir);
        foreach (var (mon, data) in genes) WriteGene(mon, data);

        void WriteGene(string mon, byte[] data)
        {
            if (h.Files.WorldGeneticsDir != null) h.Files.WriteGenome(mon, data);
            else File.WriteAllBytes(Path.Combine(gdir, mon + ".gen"), data);
        }

        var now = new List<string>(genomes);                        // the monikers the creature ends up with
        if (clone)
        {
            // GenomeStore::CloneSlot @00425BB0 per slot: a new moniker for the same genome (mother = the old moniker, no father),
            // "cloned" for it, "clone source" for the old one
            for (int i = 0; i < genomes.Count; i++)
            {
                if (genomes[i].Length == 0 || !genes.TryGetValue(genomes[i], out var gen)) { now[i] = ""; continue; }
                string nm;
                do nm = Conception.GenerateUniqueMoniker(genomes[i], "", gen[16], w, w.Engine);
                while (File.Exists(Path.Combine(gdir, nm + ".gen")));
                var copy = (byte[])gen.Clone();
                copy[17] = copy[49] = 0;                            // DeclareUnverifiedParents @00424250
                WriteGene(nm, copy);
                h.Files.MarkGenomeForAttic(genomes[i]);                   // the original's file, unused now
                genes[nm] = copy;
                now[i] = nm;
                History.RegisterConception(w, nm, gen[16], 0, 0, genomes[i], "", LifeEventType.Cloned);
            }
        }
        else
            foreach (var (mon, inc) in incoming) w.ReconcileImportedHistory(mon, inc, true);   // before the creature adds its record

        j["genomes"] = new JsonArray(now.Select(m => (JsonNode?)JsonValue.Create(m)).ToArray());
        var je = JsonSerializer.SerializeToElement(j);
        int unid = (int)w.NewUnid();
        var c = je.GetProperty("c").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        var withState = new List<Anima.C2E.Life.Creature>();
        SaveImport.ImportCreatureAgent(w, je, unid, c, gdir, new Dictionary<int, long>(), false, _ => { }, withState);
        var cr = w.Creatures[unid];
        for (int i = 1; i < now.Count; i++)
            if (now[i].Length != 0) cr.Children.Add(new ChildSlot { Moniker = now[i], Genome = genes.GetValueOrDefault(now[i]) });
        foreach (var x in withState) x.ResolveFriendAndFoe();
        Fields(h, w.Get(unid)!, je);

        if (clone)
        {   // ImportHelper copies the incoming gender (+0x20) and variant (+0x28) onto the new monikers' records
            for (int i = 0; i < genomes.Count; i++)
                if (now[i].Length != 0) { var hr = w.HistoryStore.GetCreatureHistory(now[i]); hr.Gender = incoming[genomes[i]].Gender; hr.Variant = incoming[genomes[i]].Variant; }
        }
        else
            foreach (var mon in incoming.Keys) w.HistoryStore.AddLifeEvent(mon, warp ? (LifeEventType)0x11 : LifeEventType.Imported, "", "", true);

        // ImportHelper's tail (@0056ae..): a ".warp" file (World::WarpExtension @00523F80, case-sensitive suffix) is always
        // deleted; otherwise keep == 1 leaves the file, any other keep moves it with World::MoveFileToPorch.
        if (pray.ChunkFile(name) is { } file)
        {
            if (file.EndsWith(".warp", StringComparison.Ordinal)) { try { File.Delete(file); } catch (IOException) { } }
            else if (!keep) MoveFileToPorch(w, h, file);
        }
        pray.Rescan();
        created = unid;
        return clone ? 1 : 0;
    }

    /// <summary>World::MoveFileToPorch @00523E00: the file's base name (after the last path separator;
    /// the engine's separator literal @s____ not dumped, we accept both) goes into GetPorchPath() (the world's folder + "Porch"); an existing file of that name is deleted first
    /// (DeleteFileA, then MoveFileA), and the base name is added to the world's Porch list (World+0x7BB4, saved in the world archive).
    /// Without a My Worlds folder there is no world folder, so the file stays.</summary>
    static void MoveFileToPorch(C2EWorld w, C2ECaos h, string file)
    {
        if (h.Files.Worlds.Folder(w.WorldName) is not { } folder) return;
        string baseName = Path.GetFileName(file);
        string dest = Path.Combine(folder, "Porch", baseName);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Delete(dest);
            File.Move(file, dest);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        w.PorchFiles.Add(baseName);
    }

    /// <summary>Agent::Read's CAOS-side fields for the new creature: OVs, name vars, range, CLAC, timer (SaveImport's
    /// AgentFields and Machines, without the machine stack).</summary>
    static void Fields(C2ECaos h, Agent a, JsonElement j)
    {
        var sa = h.Of(a);
        // CreatureAgent(crea, 1) numbers the creature itself 1; every other agent pointer in a CREA chunk is -1 (null)
        ICaosAgent? Ref(JsonElement v) =>
            (v.ValueKind == JsonValueKind.Object ? v.GetProperty("a").GetInt32() : v.GetInt32()) == 1 ? sa : null;
        CaosVar Var(JsonElement v)
        {
            if (v.TryGetProperty("i", out var i)) return CaosVar.Of(i.GetInt32());
            if (v.TryGetProperty("f", out var f)) return CaosVar.Of(f.GetSingle());
            if (v.TryGetProperty("s", out var s)) return CaosVar.Of(s.GetString() ?? "");
            return CaosVar.Of(Ref(v));
        }
        foreach (var ov in j.GetProperty("ov").EnumerateObject()) sa.OV[int.Parse(ov.Name)].Set(Var(ov.Value));
        foreach (var n in j.GetProperty("names").EnumerateObject()) sa.Names[n.Name] = Var(n.Value);
        sa.A.Range = j.GetProperty("rnge").GetSingle();
        sa.A.Simple = j.GetProperty("cls").GetString() == "SimpleAgent";
        sa.A.ImportClick(j);
        // timer and the machine stack (a script the world lacks leaves that machine stopped)
        SaveImport.RestoreMachines(h.World, j, a, sa, Ref, Var, _ => { }, [], true);
    }
}
