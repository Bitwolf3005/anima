using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.Creatures;

/// <summary>HistoryStore (World's creature history): the per-moniker records beyond the event types and monikers,
/// which <see cref="EmptyWorld.Histories"/> and <see cref="EmptyWorld.HistoryGeneticData"/> keep.</summary>
public sealed class HistoryStore(C2EWorld w)
{
    /// <summary>LifeEvent @0044F870 (0x98 bytes; saved by operator&lt;&lt; @0044F5C0) beyond +0 type, +14 MON1 and +24 MON2,
    /// which <see cref="EmptyWorld.Histories"/> keeps. The ctor sets only the strings and +84; AddEvent sets the rest.</summary>
    public sealed class LifeEventInfo
    {
        public uint Wtik;                                    // +4  HIST WTIK
        public int Tage = -1, Rtim, Cage = -1;               // +8  HIST TAGE, +C HIST RTIM (time()), +10 HIST CAGE
        public string Utxt = "", Foto = "", Wnam = "", Wuid = "", Netu = "", S88 = "";   // +34 +44 +54 +64 +74, +88 (unused)
        public bool X84 = true;                              // +84 (unused, saved)
    }
    /// <summary>CreatureHistory @00447F50 beyond the events and HistoryGeneticData (+24 genus, +2C mutations, +30
    /// crossovers, all -1 in the ctor). Saved by operator&lt;&lt; @004484B0.</summary>
    public sealed class HistoryInfo
    {
        public string Name = "", S34 = "";                   // +10 HIST NAME, +34 (unused, saved)
        public int Gender = -1, Variant = -1;                // +20 HIST GEND, +28 HIST VARI (Creature::Construct)
        public bool X44 = true, WarpVeteran;                 // +44 (unused, saved), +45 HIST WVET
        public readonly List<LifeEventInfo> Events = new();  // parallel to Histories[moniker]
    }
    /// <summary>The HistoryStore's per-moniker records (a std::map: NEXT/PREV walk the monikers in ordinal order).
    /// Every key of <see cref="EmptyWorld.Histories"/> has one.</summary>
    public readonly Dictionary<string, HistoryInfo> Infos = new();
    /// <summary>HistoryStore +0x14: the record GetCreatureHistory hands back for "" (outside the map, not saved).</summary>
    public HistoryInfo Dummy = new();

    /// <summary>HistoryStore::GetCreatureHistory @0044D4B0: "" gives the dummy record, any other moniker its record,
    /// made (empty, genus/gender/variant/mutations/crossovers -1) if it has none.</summary>
    public HistoryInfo GetCreatureHistory(string moniker)
    {
        if (moniker.Length == 0) return Dummy;
        if (!Infos.TryGetValue(moniker, out var h)) Infos[moniker] = h = new HistoryInfo();
        if (!w.Histories.ContainsKey(moniker)) w.Histories[moniker] = new();
        return h;
    }
    /// <summary>HistoryStore::IsThereCreatureHistory @0044D620 ("" never).</summary>
    public bool IsThereCreatureHistory(string moniker) => moniker.Length != 0 && w.Histories.ContainsKey(moniker);
    /// <summary>The genus, mutation and crossover counts of a record (-1 each, as the ctor sets them, until conception).</summary>
    public (int Genus, int Mutations, int Crossovers) Genetics(string moniker) =>
        moniker.Length != 0 && w.HistoryGeneticData.TryGetValue(moniker, out var g) ? g : (-1, -1, -1);
    /// <summary>The monikers in the HistoryStore map's order (std::less&lt;string&gt;: byte order).</summary>
    public List<string> Monikers() =>
        w.Histories.Keys.Where(k => k.Length != 0).OrderBy(k => k, StringComparer.Ordinal).ToList();
    /// <summary>Forgets a moniker's whole record (events, genetics, info).</summary>
    public void Remove(string moniker)
    {
        w.Histories.Remove(moniker); Infos.Remove(moniker); w.HistoryGeneticData.Remove(moniker);
    }
    /// <summary>Forgets every record (a world load).</summary>
    public void Clear()
    {
        w.Histories.Clear(); Infos.Clear(); w.HistoryGeneticData.Clear();
    }

    /// <summary>CreatureHistory::AddEvent @00447FB0 (decompile + disasm). A history with an empty moniker (HistoryStore's
    /// dummy record for "") adds nothing. The new LifeEvent: the type, World+0x7AB8 tick, the creature's age (LifeFaculty
    /// +0x50) and life stage (+0x48) when a creature agent has that moniker (FindCreatureAgentForMoniker), else -1 both,
    /// GetRealWorldTime() (time(NULL)), the two monikers, World::GetWorldName/GetUniqueIdentifier, NETU "". Every sim
    /// caller (conception, BORN, aging, death, HIST EVNT, PRAY import) passes broadcast = 1: script 127 is then queued
    /// for every agent (ExecuteScriptOnAllAgentsDeferred, FROM null, P1 the moniker as a string, P2 the new event's
    /// index), which DS's life event factory, creature history and GUI scripts catch. PRAY EXPO's ExportHelper passes
    /// false and raises script 127 itself once the file is written.</summary>
    public void AddLifeEvent(string moniker, LifeEventType type, string mon1, string mon2, bool broadcast)
    {
        if (moniker.Length == 0) return;
        var h = GetCreatureHistory(moniker);
        w.AddEventToList(moniker, type, mon1, mon2);
        var c = w.FindCreatureForMoniker(moniker);
        h.Events.Add(new LifeEventInfo
        {
            Wtik = w.Tick, Tage = c?.Life.Age ?? -1, Cage = c != null ? (int)c.Life.Stage : -1, Rtim = w.RealWorldTime(),
            Wnam = w.WorldName, Wuid = w.WorldUid,
        });
        if (broadcast) RaiseLifeEvent(moniker);
    }

    /// <summary>Script 127 for every agent, P1 the moniker, P2 the newest event's index.</summary>
    public void RaiseLifeEvent(string moniker) =>
        w.Scripting?.ExecuteOnAllDeferred(127, null, EngineValue.Of(moniker), EngineValue.Of(w.Histories[moniker].Count - 1));

    /// <summary>HistoryStore::GetOutOfWorldState @0044E0C0 (CAOS OOWW): 0 no record (or nothing left), 1 a genome slot
    /// holds it, 2 a creature not yet born, 3 a born creature, 4 exported, 5 a dead body still in the world, 6 dead and
    /// gone, 7 only history. Events walked newest first: the newest export (5, 16) or import (6, 17) decides "exported";
    /// a death (7) anywhere marks dead.</summary>
    public int GetOutOfWorldState(string moniker)
    {
        if (!IsThereCreatureHistory(moniker)) return 0;
        var ev = w.Histories[moniker];
        bool decided = false, exported = false, died = false;
        for (int k = ev.Count - 1; k >= 0; k--)
        {
            int t = (int)ev[k].Type;
            if (!decided && (t == 5 || t == 16)) { decided = true; exported = true; }
            else if (!decided && (t == 6 || t == 17)) { decided = true; exported = false; }
            else if (t == 7) died = true;
        }
        if (w.FindCreatureForMoniker(moniker) is { } c) return died ? 5 : c.Life.Born ? 3 : 2;
        if (died) return 6;
        if (exported) return 4;
        if (w.AnyAgentHoldsMoniker(moniker)) return 1;
        return ev.Count != 0 ? 7 : 0;
    }
}
