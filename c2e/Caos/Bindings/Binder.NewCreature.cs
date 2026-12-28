using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterNewCreature()
    {
        vm.Command("NEW: CREA", m => NewCrea(m, false));
        vm.Command("NEW: CRAG", m => NewCrea(m, true));
        // TWIN agent n (AgentRV_TWIN @00456CE0): the engine writes the agent to an in-memory archive and reads it back as a
        // new agent (n == 1: archive style 1, else 2), then RegisterClone. Here a field copy (every Agent field, then
        // ScriptedAgent's own save/load) with a new UNID; a creature also goes through CreatureSerializer and gets its
        // skeleton back (SkeletalCreature::RemakeSkeletonAfterSerialisation). What it holds is not cloned with it.
        vm.Agent("TWIN", m =>
        {
            var src = m.FetchAgent();
            int style = m.FetchInt();
            if (src is not ScriptedAgent ssa) throw new CaosRunError(9, "TWIN: no agent");
            var a = ssa.A;
            var b = new Agent { Id = w.NewUnid() };
            foreach (var f in typeof(Agent).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                if (f.Name is not (nameof(Agent.Id) or nameof(Agent.Script) or nameof(Agent.Ports) or nameof(Agent.Garbage) or nameof(Agent.Carrier)
                                   or nameof(Agent.Egg) or nameof(Agent.Slots)))
                    f.SetValue(b, f.GetValue(a));
            b.W = a.W; b.H = a.H;                       // properties since the core-box change, so not in the field copy
            b.CoreW = a.CoreW; b.CoreH = a.CoreH;
            b.Ca = a.Ca; b.CaRate = a.CaRate; b.CaState = a.CaState;
            if (a.Egg != null) b.Egg = new Anima.C2E.Life.Faculties.ChildSlot { Moniker = a.Egg.Moniker, Genome = (byte[]?)a.Egg.Genome?.Clone() };
            w.Add(b, a.Plane);
            b.NormalPlane = a.NormalPlane;
            Anima.C2E.Life.Creature? twin = null;
            if (a.Kind == Kind.Creature)
            {
                var src0 = w.Creatures[a.Id];
                twin = Anima.C2E.Life.CreatureSerializer.Load(Anima.C2E.Life.CreatureSerializer.Save(src0), w.Engine, w, b.Id);
                w.Creatures[b.Id] = twin;
                var ob = w.Bodies[a.Id];
                var nb = w.Bodies[b.Id] = new Body
                {
                    Id = b.Id, Facing = ob.Facing, WalkDir = ob.WalkDir, AtWall = ob.AtWall, AnimHold = ob.AnimHold,
                    Timer = ob.Timer, Anim = ob.Anim, NextStage = ob.NextStage, Builds = ob.Builds,
                    PregnancyStage = ob.PregnancyStage, TintStage = ob.TintStage,
                };
                if (ob.Skel != null && w.BodyArt?.Body(twin, ob.SkelStage) is { } body)
                {
                    nb.Skel = new Skeleton(body, twin.Poses, twin.Gaits);
                    nb.SkelStage = ob.SkelStage;
                    using var st = new MemoryStream();
                    using (var o = new BinaryWriter(st, System.Text.Encoding.UTF8, true))
                    {
                        ob.Skel.Write(o);
                        o.Write(ob.Skel.Dressed);
                        if (ob.Skel.Dressed) ob.Skel.WriteDress(o);
                        ob.Skel.WriteViews(o);
                    }
                    st.Position = 0;
                    using var r = new BinaryReader(st);
                    nb.Skel.Read(r);
                    if (r.ReadBoolean()) nb.Skel.ReadDress(r);
                    nb.Skel.ReadViews(r);
                }
            }
            var sb = h.Of(b);
            using var ms = new MemoryStream();
            using (var o = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) ssa.Save(o);
            ms.Position = 0;
            using (var i = new BinaryReader(ms)) sb.Load(i, id => w.Get(id) is { } x ? h.Of(x) : null);
            // then GenomeStore::ClonedEntirely @00427120: every filled slot is CloneSlot'ed onto itself (new moniker,
            // "cloned", its own file; gender and variant copied). FillSlot's ClearSlot marks the old moniker's file for
            // the attic although the source still holds it, as in DS.
            (string, byte[]) CloneSlot(string moniker, byte[] gen)
            {
                string nm = Anima.C2E.Life.Faculties.Conception.GenerateUniqueMoniker(moniker, "", gen[16], w, w.Engine);
                var copy = (byte[])gen.Clone();
                copy[17] = copy[49] = 0;
                w.MarkGenomeFileForAttic(moniker);
                h.Files.WriteGenome(nm, copy);
                Anima.C2E.Life.Faculties.History.RegisterConception(w, nm, gen[16], 0, 0, moniker, "", Anima.C2E.Life.Faculties.LifeEventType.Cloned);
                var (old, hr) = (w.HistoryStore.GetCreatureHistory(moniker), w.HistoryStore.GetCreatureHistory(nm));
                (hr.Gender, hr.Variant) = (old.Gender, old.Variant);
                return (nm, copy);
            }
            if (twin != null)    // a creature: slot 0 is itself, then its unborn children
            {
                (twin.State.Moniker, _) = CloneSlot(twin.State.Moniker, twin.GenomeData);
                foreach (var child in twin.Children)
                    if (child is { Moniker.Length: > 0, Genome: { } g })
                        (child.Moniker, child.Genome) = CloneSlot(child.Moniker, g);
                return sb;
            }
            foreach (int slot in (a.Slots?.Keys.ToList() ?? []).Append(1).Order())
            {
                if (a.GetSlot(slot) is not { Moniker.Length: > 0 } s) continue;
                if (s.Genome is not { } gen)    // only the moniker known (older save): CloneSlot fails without the file
                {
                    b.SetSlot(slot, new Anima.C2E.Life.Faculties.ChildSlot { Moniker = s.Moniker });
                    continue;
                }
                var (nm, copy) = CloneSlot(s.Moniker, gen);
                b.SetSlot(slot, new Anima.C2E.Life.Faculties.ChildSlot { Moniker = nm, Genome = copy });
            }
            return sb;
        });
        // DREA n / ASLP n: dreaming / asleep (Creature::SetWhetherDreaming / SetWhetherAsleep)
        vm.Command("DREA", m => CT(m).SetWhetherDreaming(m.FetchInt() != 0));
        vm.Command("ASLP", m => CT(m).SetWhetherAsleep(m.FetchInt() > 0));   // @0045C680: n > 0 (DREA @0045C440: n != 0)
        // BORN @0045DE10: the life clock starts (LifeFaculty::SetProperlyBorn). Born already: run error 0x5F "Creature can't be born again" (seen live).
        vm.Command("BORN", m =>
        {
            var c = CT(m);
            if (c.Life.Born) throw new CaosRunError(0x5F, "Creature can't be born again");
            c.Born();
            w.Hatched++;
            w.Note($"{C2EWorld.NameOf(c)} hatched from an egg ({c.State.Moniker}, {(c.Life.Sex == 1 ? "male" : "female")})");
        });

        // SEEE @004548C0: 0 if either is NULL, else first's CanSee(second) (the virtual at +0x68, as ESEE's test)
        vm.Int("SEEE", m =>
        {
            var a = m.FetchAgent();
            var b = m.FetchAgent();
            return a is ScriptedAgent sa && b != null && w.Senses.CanSee(sa.A.Id, C2ECaos.A(b).Id, sa.A.Range) ? 1 : 0;
        });
    }

    // NEW: CREA family gene_agent gene_slot sex variant (@004515F0): the same creature as NEWC, but the command does not
    // block: it loops FormBodyParts to completion (a build failure is run error 100), then AddCreatureToUpdateList and event 10.
    // NEW: CRAG (@00451830) = CREA plus sprite_file image_count first_image plane, which it reads and drops: the body
    // comes from the genome whatever the sprite arguments say (the gallery path it passes on is the agent manager's own).
    void NewCrea(CaosMachine m, bool crag)
    {
        int family = m.FetchInt();
        var ga = C2ECaos.A(m.FetchAgent() ?? throw new CaosRunError(9, "NEW: CREA: no gene agent"));
        int slot = m.FetchInt(), sex = m.FetchInt(), variant = m.FetchInt();
        if (crag) { m.FetchString(); m.FetchInt(); m.FetchInt(); m.FetchInt(); }
        var g = slot == 1 ? ga.Egg : ga.GetSlot(slot);
        if (slot <= 0 || string.IsNullOrEmpty(g?.Moniker)) throw new CaosRunError(0x5B, $"NEW: CREA: no genome in slot {slot} of {ga.Id}");
        if (g!.Genome == null) throw new CaosRunError(0x5B, $"NEW: CREA: slot {slot} of {ga.Id} has no genome file");
        sex = (sbyte)sex; variant = (sbyte)variant;
        if (sex == 0) sex = w.Rand(1, 2);
        if (variant == 0) variant = w.Rand(1, 8);
        if (slot == 1) ga.Egg = null; else ga.SetSlot(slot, null);
        var c = w.AddCreature(g.Genome, sex, ga.CentreX, "", g.Moniker, born: false, family: (byte)family, variant: variant, newc: true);
        w.NewcBuilding.Add(c.State.Self);
        m.Targ = h.Of(c.State.Self);
        w.NewcDrawPlane(C2ECaos.A(m.Targ!));
        w.NewcBuildDone(C2ECaos.A(m.Targ!));
        if (m.Targ is ScriptedAgent nc) nc.Scripts.Execute(10, CaosVar.Of(0), CaosVar.Of(0), CaosVar.Of(0));
    }
}
