using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Game;

/// <summary>History import on the world (C2E layer; extension methods, so the engine's world declares nothing of it).</summary>
public static class HistoryImport
{
    /// <summary>LifeEvent::operator== @0044F7D0: type, world tick, age, real time, stage, both monikers, world name and uid.</summary>
    static bool SameEvent((LifeEventType Type, string Mon1, string Mon2) a, HistoryStore.LifeEventInfo ai,
                          (LifeEventType Type, string Mon1, string Mon2, HistoryStore.LifeEventInfo Info) b) =>
        a.Type == b.Type && ai.Wtik == b.Info.Wtik && ai.Tage == b.Info.Tage && ai.Rtim == b.Info.Rtim && ai.Cage == b.Info.Cage
        && a.Mon1 == b.Mon1 && a.Mon2 == b.Mon2 && ai.Wnam == b.Info.Wnam && ai.Wuid == b.Info.Wuid;

    /// <summary>Whether an agent shows a sprite of that name (SharedGallery::QueryGalleryInUse, approximated as in HIST FOTO).</summary>
    public static bool PhotoInUse(this C2EWorld w, string photo) => w.Agents.Any(a => !a.Garbage && a.Caos is { } sa
        && sa.A.Parts.Values.Any(p => string.Equals(p.Sprite, photo, StringComparison.OrdinalIgnoreCase)));

    /// <summary>HistoryStore::ReconcileImportedHistory @0044DA60 (PRAY IMPO's ImportHelper). true: the history may be
    /// taken as it is (no record yet, or the creature is out of the world and its past matches); false: a clone.
    /// With <paramref name="commit"/> the record is stored (state 0: copied in; state 4: the incoming events up to the
    /// last export/import match, the rest as the incoming history has them, then the store's own later events, after
    /// WipeHistoryHelper). Any other state (the creature, or its remains, is still here) gives false.</summary>
    public static bool ReconcileImportedHistory(this C2EWorld w, string moniker, IncomingHistory inc, bool commit)
    {
        int state = w.HistoryStore.GetOutOfWorldState(moniker);
        if (state == 0)
        {
            if (commit) w.StoreHistory(moniker, inc);
            return true;
        }
        if (state != 4) return false;
        var have = w.Histories[moniker];
        var info = w.HistoryStore.GetCreatureHistory(moniker);
        int last = -1;                                   // newest export (5) or warp export (0x10), by FindLifeEventReverse
        for (int k = have.Count - 1; k >= 0 && last < 0; k--)
            if ((int)have[k].Type is 5 or 0x10) last = k;
        if (last == -1 || last >= inc.Events.Count) return false;
        for (int k = 0; k <= last; k++)
            if (!SameEvent(have[k], info.Events[k], inc.Events[k])) return false;
        if (info.Name != inc.Name || info.Gender != inc.Gender || w.HistoryStore.Genetics(moniker).Genus != inc.Genus || info.Variant != inc.Variant)
            return false;
        if (commit)
        {
            // the inline vector code of the engine gives incoming[0..last] + incoming[last+1..] + store[last+1..]
            var merged = new IncomingHistory
            {
                Name = inc.Name, S34 = inc.S34, Gender = inc.Gender, Genus = inc.Genus, Mutations = inc.Mutations,
                Crossovers = inc.Crossovers, Variant = inc.Variant,
                X44 = info.X44 && inc.X44, WarpVeteran = info.WarpVeteran || inc.WarpVeteran,
            };
            merged.Events.AddRange(inc.Events);
            for (int k = last + 1; k < have.Count; k++) merged.Events.Add((have[k].Type, have[k].Item2, have[k].Item3, info.Events[k]));
            // WipeHistoryHelper: fails while an old photo is shown by an agent
            if (info.Events.Any(e => e.Foto.Length != 0 && w.PhotoInUse(e.Foto)))
                throw new global::Anima.C2E.Caos.CaosRunError(global::Anima.C2E.Caos.CaosRunError.BasicException,"Photo in use during history reconciliation");
            foreach (var e in info.Events) e.Foto = "";
            w.HistoryStore.Remove(moniker);
            w.StoreHistory(moniker, merged);
        }
        return true;
    }

    /// <summary>The store's record for <paramref name="moniker"/> replaced by <paramref name="h"/> (as a world load or
    /// CreatureHistory::operator= does; no script 127).</summary>
    public static void StoreHistory(this C2EWorld w, string moniker, IncomingHistory h)
    {
        var evs = w.Histories[moniker] = new();
        var hi = w.HistoryStore.Infos[moniker] = new HistoryStore.HistoryInfo
        {
            Name = h.Name, S34 = h.S34, Gender = h.Gender, Variant = h.Variant, X44 = h.X44, WarpVeteran = h.WarpVeteran,
        };
        foreach (var (type, m1, m2, li) in h.Events) { evs.Add((type, m1, m2)); hi.Events.Add(li); }
        w.HistoryGeneticData[moniker] = (h.Genus, h.Mutations, h.Crossovers);
    }
}
