using System.Collections.Generic;

namespace Anima.C2E.Life.Faculties{
    /// <summary>
    /// The creature's side of the world's history (the HistoryStore is the host's) and of its
    /// genome slots: <c>GenomeStore::RegisterConceptionEventAndBasicData</c> @00426F50,
    /// <c>LifeFaculty::SetProperlyBorn</c> @00436DF0 (CAOS BORN, <c>Command_BORN</c> @0045DE10),
    /// <c>GenomeStore::MoveSlotFrom</c> @004252E0 and <c>ClearSlot</c> @004250F0 (CAOS GENE
    /// MOVE, used by the egg-laying script <c>scrp 4 0 0 65</c>).
    ///
    /// Pregnancy itself has no more engine code: progesterone (chemical 48) drives the body
    /// (<see cref="ICreatureHost.SetPregnancyStage"/>), and the genome's involuntary action 1
    /// runs the laying script, which moves the last filled slot into the egg.
    ///
    /// Engine quirks kept:
    /// - A history is looked up (and so created) for any moniker. An empty one gets
    ///   HistoryStore::GetCreatureHistory @0044D4B0's dummy record (+0x14, outside the map), and
    ///   CreatureHistory::AddEvent @00447FB0 adds nothing to a history with an empty moniker: BORN
    ///   on a creature with no parents adds no "child born" events (the host skips "").
    /// - BORN takes the parents from the first life event if it is "conceived" or "spliced",
    ///   else from the creature's own mother and father monikers.
    /// - MoveSlotFrom only moves the moniker: the source slot is emptied, the genome file
    ///   stays where it is; moving an empty slot clears the target.
    /// </summary>
    public static class History
    {
        /// <summary>RegisterConceptionEventAndBasicData @00426F50: the child's history gets its
        /// genus (raw genus byte, +0x24), mutation (+0x2C) and crossover (+0x30) counts (the
        /// Genome's +0x38/+0x3C) and the event; "conceived" also gives the mother "became
        /// pregnant" and the father "impregnated", "cloned" gives the source "clone source".</summary>
        public static void RegisterConception(ICreatureHost h, string child, int genus,
            int mutations, int crossovers, string mon1, string mon2, LifeEventType type)
        {
            h.SetHistoryGeneticData(child, genus, mutations, crossovers);
            h.AddLifeEvent(child, type, mon1, mon2);
            if (type == LifeEventType.Conceived)
            {
                h.AddLifeEvent(mon1, LifeEventType.BecamePregnant, child, mon2);
                h.AddLifeEvent(mon2, LifeEventType.Impregnated, child, mon1);
            }
            else if (type == LifeEventType.Cloned)
                h.AddLifeEvent(mon1, LifeEventType.CloneSource, child, "");
        }

        /// <summary>Command_BORN @0045DE10 and SetProperlyBorn @00436DF0. False (CAOS run
        /// error 0x5F) if the creature was already born.</summary>
        public static bool Born(Creature c)
        {
            if (c.Life.Born) return false;
            c.Life.Born = true;
            SetProperlyBorn(c.Host, c.State.Moniker, c.State.MotherMoniker, c.State.FatherMoniker);
            return true;
        }

        /// <summary>The history part of SetProperlyBorn: "born" for the creature, "child born"
        /// for each parent. <paramref name="mum"/> and <paramref name="dad"/> are the creature's
        /// own mother and father monikers.</summary>
        public static void SetProperlyBorn(ICreatureHost h, string me, string mum, string dad)
        {
            var first = h.GetLifeEvent(me, 0);
            if (first is (LifeEventType t, string m1, string m2)
                && (t == LifeEventType.Conceived || t == LifeEventType.Spliced))
            {
                mum = m1; dad = m2;
            }
            h.AddLifeEvent(me, LifeEventType.Born, mum, dad);
            h.AddLifeEvent(mum, LifeEventType.ChildBorn, me, dad);
            h.AddLifeEvent(dad, LifeEventType.ChildBorn, me, mum);
        }

        /// <summary>The moniker in slot <paramref name="slot"/> (1..n; past the end = "").</summary>
        public static string SlotMoniker(List<ChildSlot> slots, int slot) =>
            slot >= 1 && slot <= slots.Count ? slots[slot - 1].Moniker : "";

        /// <summary>MoveSlotFrom @004252E0 between two creatures' slots 1..n.</summary>
        public static void MoveSlotFrom(List<ChildSlot> dst, int dstSlot, List<ChildSlot> src,
            int srcSlot, ICreatureHost h) => PutSlot(dst, dstSlot, TakeSlot(src, srcSlot), h);

        /// <summary>The source half of MoveSlotFrom, for a target that is not a creature (an
        /// egg): empties the slot and hands back what it held.</summary>
        public static ChildSlot TakeSlot(List<ChildSlot> src, int srcSlot)
        {
            var taken = new ChildSlot();
            if (srcSlot < 1 || srcSlot > src.Count) return taken;
            ChildSlot from = src[srcSlot - 1];
            taken.Moniker = from.Moniker; taken.Genome = from.Genome;
            from.Moniker = ""; from.Genome = null;
            return taken;
        }

        /// <summary>The target half of MoveSlotFrom, from a slot that is not a creature's.</summary>
        public static void PutSlot(List<ChildSlot> dst, int dstSlot, ChildSlot from, ICreatureHost h)
        {
            if (from.Moniker.Length == 0) { ClearSlot(dst, dstSlot, h); return; }
            while (dst.Count < dstSlot) dst.Add(new ChildSlot());
            dst[dstSlot - 1].Moniker = from.Moniker;
            dst[dstSlot - 1].Genome = from.Genome;
        }

        /// <summary>ClearSlot @004250F0: a filled slot's genome file goes to the attic.</summary>
        public static void ClearSlot(List<ChildSlot> slots, int slot, ICreatureHost h)
        {
            if (slot < 1 || slot > slots.Count || slots[slot - 1].Moniker.Length == 0) return;
            h.MarkGenomeFileForAttic(slots[slot - 1].Moniker);
            slots[slot - 1].Moniker = "";
            slots[slot - 1].Genome = null;
        }
    }
}
