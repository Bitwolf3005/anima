using Anima.C2E.Caos;

namespace Anima.C2E.Game;

/// <summary>The CAOS ops that read or write DS's own creature files (they need the C2E layer, so the DS
/// layer adds them to a world's bindings in <see cref="C2ELayer.Use"/>).</summary>
static class CreatureFileBindings
{
    public static void Register(CaosVm vm, C2ECaos h)
    {
        var w = h.W;
        // PRAY EXPO tag_chunk_type @0056B8F0 (ExportHelper): TARG creature -> My Creatures/[NAME_]MONIKER.ds.creature (GLST, CREA,
        // GENE per slot, the tag chunk incl. "Pray Extra *" name vars); the creature is removed after a non-warp export, then
        // script 127 per moniker. 0 ok, 1 file exists. TARG==OWNR sets Dying instead of killing. Not ported: warp export (type 0x10,
        // comes with the NET: warp ops).
        vm.Int("PRAY EXPO", m =>
        {
            string type = m.FetchString();
            var a = C2ECaos.A(m.Target ?? throw new CaosRunError(CaosRunError.InvalidTarg, "PRAY EXPO: no target"));
            if (a.Kind != Kind.Creature || !w.Creatures.ContainsKey(a.Id)) throw new CaosRunError(0x3E, "PRAY EXPO: not a creature");
            type = type.Length == 0 ? "EXPC" : type.Length >= 4 ? type[..4] : type + new string(type[^1], 4 - type.Length);
            string dir = h.Files.Pray.MainDir(1) ?? throw new CaosRunError(0x68, "PRAY EXPO: no directory", "no directory");
            int r = CreatureFileSave.ExportCreature(w, a.Id, type, dir, out _);
            if (r == 0)
            {
                var slots = CreatureFileSave.GenomeSlots(w.Creatures[a.Id]).Select(s => s.Moniker).ToList();
                // ExportHelper's bool: TARG == OWNR (the creature exports itself) sets Agent+0xB7D instead of KillAgent, so
                // UpdateAllAgents kills it after its turn and the running script isn't pulled from under it
                if (m.Owner == m.Target) a.Dying = true; else w.Kill(a);
                h.Files.Pray.Rescan();
                foreach (var mon in slots) w.HistoryStore.RaiseLifeEvent(mon);   // script 127 per moniker, after the kill (handler @0056B240)
            }
            return r;
        });
        // PRAY IMPO name doIt keep @00569990 → ImportHelper (PrayImport): 0 imported, 1 cloned, 2 chunk missing, 4 bad file;
        // doIt != 1 only reports whether it would be a clone. TARG becomes the new creature.
        vm.Int("PRAY IMPO", m =>
        {
            string name = m.FetchString(); int doIt = m.FetchInt(); int keep = m.FetchInt();
            int r = PrayImport.Import(w, h, name, doIt == 1, keep == 1, out long id);
            if (id != 0) m.Targ = h.Of(id);
            return r;
        });
    }
}
