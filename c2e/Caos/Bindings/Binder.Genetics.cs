using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterGenetics()
    {
        // HHLD @0045BB70: the creature the hand holds (PointerAgent::GetHandHeldSkeletalCreature), else NULL
        vm.Agent("HHLD", _ => w.Pointer.Held is Agent a ? h.Of(a) : null);   // @0045BB70: the pointer's hand-holding creature (+0xCE0)
        // MOVS @00454440: TARG's movement status (virtual +0x30 on Agent+4, the test MVSF errors on): 0 autonomous,
        // 1 the pointer itself, 2 floating, 3 in a vehicle, 4 carried (by the hand too); C2EWorld.GetMovementStatus
        vm.Int("MOVS", m => w.GetMovementStatus(T(m).Id));
        // HGHT @004544C0: TARG's height (virtual +0x4C), rounded to nearest even
        vm.Int("HGHT", m => (int)Math.Round((float)T(m).H, MidpointRounding.ToEven));
        // WDTH @004542A0: the same with the width (virtual +0x48)
        vm.Int("WDTH", m => (int)Math.Round((float)T(m).W, MidpointRounding.ToEven));
        Num("DFTX", m => DownFoot(m).x);
        Num("DFTY", m => DownFoot(m).y);
        vm.String("GTOS", m => { int slot = m.FetchInt(); return Gtos(T(m), slot); });
        // GENE MOVE dst dslot src sslot @0045DAB0: GenomeStore::MoveSlotFrom @004252E0 (fill the destination, then empty the
        // source; an empty source only clears the destination); a slot below 1 is run error 0x5B.
        vm.Command("GENE MOVE", m =>
        {
            var dst = m.FetchAgent(); int ds = m.FetchInt();
            var src = m.FetchAgent(); int ss = m.FetchInt();
            if (ds < 1 || ss < 1) throw new CaosRunError(0x5B, "GENE MOVE: slot below 1");   // @0045DAB0, before the agents are resolved
            if (dst == null || src == null) throw CaosRunError.NullHandle();
            Agent d = C2ECaos.A(dst), s = C2ECaos.A(src);
            var (mon, gen) = GeneSlot(s, ss);
            FillSlot(d, ds, mon.Length == 0 ? null : new Anima.C2E.Life.Faculties.ChildSlot { Moniker = mon, Genome = gen });
            if (mon.Length == 0) return;
            // The source is emptied without the attic: its file now belongs to the destination.
            if (s.Kind == Kind.Creature && C(s) is { } sc) sc.TakeGenomeSlot(ss);
            else s.SetSlot(ss, null);
        });
        // GENE LOAD agent slot name @0045DC10 → GenomeStore::LoadEngineeredFile @00425440: a random "name.gen" (name may hold
        // wildcards) from the genetics dirs, a new moniker with no parents, the history event "engineered" (2) naming the file.
        // A slot below 1 is run error 0x5B, no file 0x5D.
        vm.Command("GENE LOAD", m =>
        {
            var a = m.FetchAgent(); int slot = m.FetchInt(); string name = m.FetchString();
            if (slot < 1) throw new CaosRunError(0x5B, "GENE LOAD: slot below 1");
            if (a == null) throw CaosRunError.NullHandle();
            var d = C2ECaos.A(a);
            var files = name.IndexOfAny(['/', '\\']) >= 0 ? [] : h.Files.Pray.GeneticsDirs.Where(Directory.Exists)
                .SelectMany(dir => Directory.GetFiles(dir, name + ".gen")).ToList();
            if (files.Count == 0) throw new CaosRunError(0x5D, "GENE LOAD: no genome file " + name);
            string file = files[w.Rand(0, files.Count - 1)];
            var genome = File.ReadAllBytes(file);
            string moniker = Anima.C2E.Life.Faculties.Conception.GenerateUniqueMoniker("", "", genome[16], w, w.Engine);
            // Genome::DeclareUnverifiedParents @00424250: both parent monikers emptied (bytes 13 and 45 past "dna3")
            genome[17] = genome[49] = 0;
            FillSlot(d, slot, new Anima.C2E.Life.Faculties.ChildSlot { Moniker = moniker, Genome = genome });
            h.Files.WriteGenome(moniker, genome);
            Anima.C2E.Life.Faculties.History.RegisterConception(w, moniker, genome[16], 0, 0, "", Path.GetFileName(file),
                Anima.C2E.Life.Faculties.LifeEventType.Engineered);
        });
        // GENE CROS child cslot mum mslot dad dslot mumChance mumDegree dadChance dadDegree @0045D910 → GenomeStore::CrossoverFrom
        // @00426010: the child's slot gets the cross of the two slots' genomes. Child slot < 1 is error 0x5B; a chance or degree
        // outside 0..255 is 0x4A; a slot with no moniker (or none such) fails the cross: 0x5B.
        vm.Command("GENE CROS", m =>
        {
            var ch = m.FetchAgent(); int cs = m.FetchInt();
            var mu = m.FetchAgent(); int ms = m.FetchInt();
            var da = m.FetchAgent(); int ds = m.FetchInt();
            int mc = m.FetchInt(), md = m.FetchInt(), dc = m.FetchInt(), dd = m.FetchInt();
            if (cs < 1) throw new CaosRunError(0x5B, "GENE CROS: slot below 1");
            if (mc is < 0 or > 255 || md is < 0 or > 255 || dc is < 0 or > 255 || dd is < 0 or > 255)
                throw new CaosRunError(0x4A, "GENE CROS: mutation value out of range");
            if (ch == null || mu == null || da == null) throw CaosRunError.NullHandle();
            Agent c = C2ECaos.A(ch);
            var (mm, mg) = GeneSlot(C2ECaos.A(mu), ms); var (dm, dg) = GeneSlot(C2ECaos.A(da), ds);
            var child = mg == null || dg == null ? null
                : Anima.C2E.Life.Faculties.Conception.CrossGenomes(mm, mg, dm, dg, mc, md, dc, dd, w, w.Engine, Anima.C2E.Life.Faculties.LifeEventType.Spliced);   // the command passes false: event "spliced" (1)
            if (child == null) throw new CaosRunError(0x5B, "GENE CROS: parent slot has no genome");
            FillSlot(c, cs, child);
            h.Files.WriteGenome(child.Moniker, child.Genome!);
        });
        // GENE KILL agent slot @0045DB90: GenomeStore::ClearSlot; slot below 1 is error 0x5B.
        vm.Command("GENE KILL", m =>
        {
            var a = m.FetchAgent(); int slot = m.FetchInt();
            if (slot < 1) throw new CaosRunError(0x5B, "GENE KILL: slot below 1");
            if (a == null) throw CaosRunError.NullHandle();
            var d = C2ECaos.A(a);
            FillSlot(d, slot, null);
        });
        // GENE CLON dst dslot src sslot @0045DD20: GenomeStore::CloneSlot @00425BB0: a new moniker for the same genome (mother =
        // the old moniker, no father), history event "cloned"; a destination slot below 1, a source slot below 0 or an
        // empty source is error 0x5B.
        vm.Command("GENE CLON", m =>
        {
            var dst = m.FetchAgent(); int ds = m.FetchInt();
            var src = m.FetchAgent(); int ss = m.FetchInt();
            // CloneSlot may read slot 0, a creature's own genome (@0045DD20 tests dst < 1, src < 0).
            if (ds < 1 || ss < 0) throw new CaosRunError(0x5B, "GENE CLON: slot below 1");
            if (dst == null || src == null) throw CaosRunError.NullHandle();
            Agent d = C2ECaos.A(dst);
            var (mon, gen) = GeneSlot(C2ECaos.A(src), ss);
            if (gen == null || mon.Length == 0) throw new CaosRunError(0x5B, "GENE CLON: source slot has no genome");
            string nm = Anima.C2E.Life.Faculties.Conception.GenerateUniqueMoniker(mon, "", gen[16], w, w.Engine);
            var copy = (byte[])gen.Clone();
            copy[17] = copy[49] = 0;
            FillSlot(d, ds, new Anima.C2E.Life.Faculties.ChildSlot { Moniker = nm, Genome = copy });
            h.Files.WriteGenome(nm, copy);
            Anima.C2E.Life.Faculties.History.RegisterConception(w, nm, gen[16], 0, 0, mon, "", Anima.C2E.Life.Faculties.LifeEventType.Cloned);
        });
        vm.Command("GIDS ROOT", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "GIDS: no output stream");
            m.Output.Append(Ids(m.World.Scriptorium.All.Select(s => s.Family)));
        });
        vm.Command("GIDS FMLY", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "GIDS: no output stream");
            int f = m.FetchInt() & 0xff;
            m.Output.Append(Ids(m.World.Scriptorium.All.Where(s => (s.Family & 0xff) == f).Select(s => s.Genus)));
        });
        vm.Command("GIDS GNUS", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "GIDS: no output stream");
            int f = m.FetchInt() & 0xff, g = m.FetchInt() & 0xff;
            m.Output.Append(Ids(m.World.Scriptorium.All.Where(s => (s.Family & 0xff) == f && (s.Genus & 0xff) == g).Select(s => s.Species)));
        });
        vm.Command("GIDS SPCS", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "GIDS: no output stream");
            int f = m.FetchInt() & 0xff, g = m.FetchInt() & 0xff, sp = m.FetchInt() & 0xffff;
            m.Output.Append(Ids(m.World.Scriptorium.All.Where(s => (s.Family & 0xff) == f && (s.Genus & 0xff) == g && (s.Species & 0xffff) == sp).Select(s => s.Event)));
        });
        // HIST EVNT moniker type mon1 mon2 @0044A910: CreatureHistory::AddEvent. Type 12 (laid an egg) also counts
        // the egg for the run's tallies, as the C# lay-egg case did.
        vm.Command("HIST EVNT", m =>
        {
            string mon = m.FetchString(); int type = m.FetchInt(); string m1 = m.FetchString(), m2 = m.FetchString();
            w.AddLifeEvent(mon, (Anima.C2E.Life.Faculties.LifeEventType)type, m1, m2);
            if (type == (int)Anima.C2E.Life.Faculties.LifeEventType.LaidAnEgg) w.EggsLaid++;
        });
    }

    // DFTX @0045BC90 / DFTY @0045BCC0: the creature's down foot (virtual +0x194)
    (float x, float y) DownFoot(CaosMachine m)
    {
        var a = Cr(m);
        return w.Bodies.TryGetValue(a.Id, out var b) && b.Skel is { } s ? (s.DownX, s.DownY) : ((float)a.CentreX, (float)(a.Y + a.H));
    }
    // GTOS slot @0045D430: the moniker in TARG's genome store slot (virtual +0x2C): a creature's slot 0 is its own,
    // 1.. its unborn children; an egg holds slot 1 (Agent.Egg); "" past the end or for other agents.
    string Gtos(Agent a, int slot)
    {
        if (a.Kind == Kind.Creature && C(a) is { } c) return slot == 0 ? c.State.Moniker : Anima.C2E.Life.Faculties.History.SlotMoniker(c.Children, slot);
        return a.GetSlot(slot)?.Moniker ?? "";
    }
    // A slot's (moniker, genome): a creature's slot 0 is itself, 1.. its unborn children; other agents hold slots in Agent.GetSlot.
    (string Moniker, byte[]? Genome) GeneSlot(Agent a, int slot)
    {
        if (a.Kind == Kind.Creature && C(a) is { } c)
            return slot == 0 ? (c.State.Moniker, c.GenomeData)
                : slot >= 1 && slot <= c.Children.Count ? (c.Children[slot - 1].Moniker, c.Children[slot - 1].Genome) : ("", null);
        var s = a.GetSlot(slot);
        return (s?.Moniker ?? "", s?.Genome);
    }
    // GenomeStore::FillSlot @00426910 (slot >= 1): ClearSlot first, so what the slot held goes to the attic; null or
    // an empty moniker only clears (ClearSlot @004250F0).
    void FillSlot(Agent a, int slot, Anima.C2E.Life.Faculties.ChildSlot? s)
    {
        var (old, _) = GeneSlot(a, slot);
        if (old.Length > 0) w.MarkGenomeFileForAttic(old);
        if (s is { Moniker.Length: 0 }) s = null;
        if (a.Kind == Kind.Creature && C(a) is { } c)
        {
            if (s == null) { Anima.C2E.Life.Faculties.History.TakeSlot(c.Children, slot); return; }
            while (c.Children.Count < slot) c.Children.Add(new Anima.C2E.Life.Faculties.ChildSlot());
            c.Children[slot - 1] = new Anima.C2E.Life.Faculties.ChildSlot { Moniker = s.Moniker, Genome = s.Genome };
        }
        else a.SetSlot(slot, s);
    }
    // GIDS ROOT/FMLY/GNUS/SPCS @004658C0..: the installed scripts' families / genera / species / events as "%d " each,
    // ascending; no output stream is run error 0x5E (the arguments are fetched after that check).
    static string Ids(IEnumerable<int> ids) => string.Concat(ids.Distinct().Order().Select(i => i + " "));
}
