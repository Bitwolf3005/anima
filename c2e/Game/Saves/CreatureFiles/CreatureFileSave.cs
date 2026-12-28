using Anima.C2E.Life.Faculties;
using System.Text;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>Creature files (G3): a creature's history and CREA root for PRAY export.</summary>
public static class CreatureFileSave
{
    /// <summary>The archive version a CREA/GLST chunk is written with (the engine's current one; the live export had 39).</summary>
    public const int ArchiveVersion = 39;

    /// <summary>One CreatureHistory record (operator&lt;&lt; @004484B0): the world save's "histories" entry and a GLST entry.</summary>
    public static Rec History(C2EWorld w, string moniker)
    {
        var events = w.Histories[moniker];
        var h = w.HistoryStore.Infos[moniker];
        var g = w.HistoryStore.Genetics(moniker);
        return Fields(("moniker", moniker), ("name", h.Name), ("gender", h.Gender), ("genus", g.Genus),
            ("variant", h.Variant),
            ("events", events.Select((e, i) =>
            {
                var l = h.Events[i];
                return (object?)Fields(("type", (int)e.Item1), ("world_tick", (int)l.Wtik), ("age_ticks", l.Tage),
                    ("real_time", l.Rtim), ("stage", l.Cage), ("mon1", e.Item2), ("mon2", e.Item3), ("user_text", l.Utxt),
                    ("photo", l.Foto), ("world_name", l.Wnam), ("world_uid", l.Wuid), ("network_user", l.Netu),
                    ("x84", l.X84 ? 1 : 0), ("s88", l.S88));
            }).ToList()),
            ("mutations", g.Mutations), ("crossovers", g.Crossovers), ("x44", h.X44 ? 1 : 0),
            ("warp_veteran", h.WarpVeteran ? 1 : 0), ("s34", h.S34));
    }

    /// <summary>The creature as a CREA chunk's root: its record built the way <see cref="World"/> builds a creature born
    /// since the load (no template), every pointer to another agent null.</summary>
    public static Ref CreatureRoot(C2EWorld w, long id, SaveScripts shared)
    {
        var a = w.Get(id) ?? throw new InvalidDataException($"CreatureFileSave.CreatureRoot: no agent {id}");
        var self = New(Class(a));
        Ref? Agent(long x) => x == id ? self : null;
        var record = self.Target!;
        record["agent"] = new Rec();
        foreach (var (k, v) in WorldSave.Agent(w, a, Agent, shared)) ((Rec)record["agent"]!)[k] = v;
        BlankCreature(record);
        Creature(w, id, record, Agent);
        var empty = shared.Unfilled.ToList();
        if (empty.Count > 0) throw new InvalidDataException("records pointed at but never filled: " + string.Join(", ", empty));
        return self;
    }

    /// <summary>The genome slots of a creature, own first: moniker and .gen bytes (null when only the moniker is known).</summary>
    public static List<(string Moniker, byte[]? Genome)> GenomeSlots(Anima.C2E.Life.Creature c)
    {
        var slots = new List<(string, byte[]?)> { (c.State.Moniker, c.GenomeData) };
        slots.AddRange(c.Children.Where(s => s.Moniker.Length != 0).Select(s => (s.Moniker, s.Genome)));
        return slots.Where(s => s.Item1.Length != 0).ToList();
    }

    /// <summary>PRAY EXPO's ExportHelper @0056B8F0 for a non-warp export of creature <paramref name="id"/>: the file
    /// <c>dir/NAME.ds.creature</c> with GLST, CREA, one GENE per genome slot and the tag chunk of type <paramref name="type"/>.
    /// Gives 0 on success, 1 when the file is there already (nothing written). The caller removes the creature.</summary>
    public static int ExportCreature(C2EWorld w, long id, string type, string dir, out string file)
    {
        var c = w.Creatures[id];
        var slots = GenomeSlots(c);
        string moniker = c.State.Moniker;
        // Handler @0056B240: history name (+ "_" when not empty) + moniker + catalogue "export_extra_extension" (".ds"),
        // '-' to '_', MakeFilenameSafe; ExportHelper adds ".creature".
        string cname = w.HistoryStore.Infos[moniker].Name;
        string safe = WorldList.SafeName(((cname.Length != 0 ? cname + "_" : "") + moniker + ".ds").Replace('-', '_'));
        file = Path.Combine(dir, safe + ".creature");
        if (File.Exists(file)) return 1;

        // ExportHelper adds the event with broadcast false (CreatureHistory::AddEvent, type 5); the handler raises script 127.
        foreach (var (m, _) in slots) w.HistoryStore.AddLifeEvent(m, LifeEventType.Exported, "", "", false);

        Directory.CreateDirectory(dir);
        string pre = moniker + "." + type;
        var glst = Fields([.. slots.Select(s => (s.Moniker, (object?)History(w, s.Moniker))).OrderBy(p => p.Moniker, StringComparer.Ordinal)]);
        PrayFile.Append(file, "GLST", pre + ".glist.creature",
            SaveFile.Pack(ArchiveHeader, OfHistories(ArchiveVersion, glst).SerializeHistoryArchive()));
        PrayFile.Append(file, "CREA", pre + ".creature",
            SaveFile.Pack(ArchiveHeader, OfObject(ArchiveVersion, CreatureRoot(w, id, new SaveScripts())).SerializeObjectArchive()));
        foreach (var (m, genome) in slots)
            if (genome != null) PrayFile.Append(file, "GENE", m + "." + type + ".genetics", genome);

        var h = w.HistoryStore.Infos[moniker];
        var last = h.Events[^1];
        var ints = new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            ["Exported At World Time"] = (int)last.Wtik, ["Creature Age In Ticks"] = last.Tage,
            ["Exported At Real Time"] = last.Rtim, ["Creature Life Stage"] = last.Cage,
            ["Gender"] = h.Gender, ["Genus"] = w.HistoryStore.Genetics(moniker).Genus + 1, // ExportHelper: history +0x24 + 1 (0056cb48)
["Variant"] = h.Variant,
            ["Pregnancy Status"] = c.IsPregnant() ? 1 : 0,
        };
        var strs = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["Exported From World Name"] = last.Wnam, ["Exported From World UID"] = last.Wuid,
            ["Native Network User"] = h.Events[0].Netu, ["Last Network User"] = last.Netu,
            ["Creature Name"] = h.Name,
            ["Head Gallery"] = w.Bodies.TryGetValue(id, out var b) && b.Skel is { } k ? k.HeadStem : "",
        };
        // Name vars of the creature agent starting "Pray Extra " go in whole: an int var as an int tag, a string var as a string tag.
        if (w.Get(id)?.Caos is { } sa)
            foreach (var (nk, v) in sa.Names)
            {
                if (!nk.StartsWith("Pray Extra ", StringComparison.Ordinal) || nk.Length <= 11) continue;
                if (v.Type == Anima.C2E.Caos.CaosType.Int) ints[nk] = v.Int;
                else if (v.Type == Anima.C2E.Caos.CaosType.String) strs[nk] = v.String;
            }
        PrayFile.Append(file, type, pre, PrayFile.TagBlock(ints, strs));
        return 0;
    }
}
