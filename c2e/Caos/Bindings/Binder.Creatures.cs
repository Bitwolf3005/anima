using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterCreatures()
    {
        // FRMA @0046F550: the agent that owns the output port input idx listens to (null with no such port or connection)
        vm.Agent("PRT: FRMA", m =>
        {
            var t = T(m);
            return t.Ports?.GetInput(m.FetchInt())?.From is { } o && w.Get(o.Owner) is { } src ? h.Of(src) : null;
        });

        // --- creatures
        // STIM WRIT @0045C7C0 → Stimulus::Process(true) @00433FF0, type 3: only the creature in the collection that is
        // the target (one still building in NEWC is not); strength 0 = 1.0, no learning (Stimulus.FromGene). The walk is GetCreatureByIndex @004A2750 (out of range = null).
        // STIM SHOU/SIGN/TACT (types 0-2, same handler): OWNR must be valid (error 8, before the fetches); the sender is OWNR,
        // and Stimulus::Process broadcasts it to every creature that hears/sees/touches OWNR (C2EWorld.Broadcast).
        for (int ty = 0; ty < 3; ty++)
        {
            int type = ty;
            vm.Command(new[] { "STIM SHOU", "STIM SIGN", "STIM TACT" }[ty], m =>
            {
                if (m.Owner == null) throw new CaosRunError(8, "STIM without OWNR");
                int gene = m.FetchInt();
                float strength = m.FetchFloat();
                var st = Anima.C2E.Life.Faculties.Stimulus.FromGene(gene, strength, C2ECaos.A(m.Owner).Id, (m.Script?.Event ?? 0) & 0xffff);
                st.Type = type;
                w.Broadcast(st);
            });
        }
        vm.Command("STIM WRIT", m =>
        {
            var to = m.FetchAgent();
            int gene = m.FetchInt();
            float strength = m.FetchFloat();
            if (to != null && !w.NewcBuilding.Contains(C2ECaos.A(to)?.Id ?? 0) && C(C2ECaos.A(to)) is { } c)
            {
                c.Stimulate(gene, strength, m.Owner?.Unid ?? 0, (m.Script?.Event ?? 0) & 0xffff);   // Classifier::Event & 0xffff (asm 0045C19D)
            }
        });
        vm.Command("CHEM", m =>                          // on TARG
        {
            int chem = m.FetchInt();
            float amount = m.FetchFloat();
            // @0045C1E0: a creature TARG only; chemical outside 0..255 is run error 0x1E
            if (C(T(m)) is { } c)
            {
                if (chem < 0 || chem > 255) throw new CaosRunError(0x1E, "Chemical index out of range");
                c.AddChemical(chem, amount);
            }
        });
        // @0045C2A0: range first (0x1E), then GetCreatureTarg
        vm.Float("CHEM", m =>
        {
            int chem = m.FetchInt();
            if (chem < 0 || chem > 255) throw new CaosRunError(0x1E, "Chemical index out of range");
            return (float)CT(m).GetChemical(chem);
        });
        // ZOMB @0045C560: LifeFaculty::SetWhetherZombie(n > 0), through SetState (Creature.SetLifeState), then the two creature virtuals
        // (StopAllScripts, ShowPose(0x3A, 0)) when TARG is not OWNR and not dead. The r-value @0045C650: life state 0.
        // DRIV @0045C0A0: nothing unless TARG is a creature; from OWNR with the running script's event.
        vm.Command("DRIV", m =>
        {
            int d = m.FetchInt();
            float amount = m.FetchFloat();
            if (C(T(m)) is { } c) c.Drive(d, amount, m.Owner?.Unid ?? 0, m.Script?.Event ?? -1);
        });
        vm.Command("ZOMB", m =>
        {
            int n = m.FetchInt();
            CT(m).SetWhetherZombie(n > 0);
            // then, for n > 0, a state other than dead and TARG not OWNR: StopAllScripts (+0x24) and ShowPose(0x3A, 0) (+0x70)
            if (n > 0 && CT(m).Life.State != Anima.C2E.Life.LifeState.Dead&& m.Owner != m.Targ)
            {
                var c = CT(m);
                w.StopAllScripts(c);
                w.Bodies.TryGetValue(T(m).Id, out var cb);
                if (cb?.HoldingHands != true && cb != null) { cb.WalkDir = 0; cb.Anim = ""; cb.Skel?.ShowPose(0x3A); }
            }
        });
        // CreatureHandlers::Command_AGES @0045D370: n times LifeFaculty::ForceAgeing @004367B0 on the creature TARG
        // (each a fresh GetCreatureTarg; n <= 0 does nothing)
        vm.Command("AGES", m => { int n = m.FetchInt(); for (; n > 0; n--) { var c = CT(m); c.Life.ForceAgeing(c.ServicesOverride ?? c); } });
        vm.Int("ZOMB", m => CT(m).Life.State == Anima.C2E.Life.LifeState.Zombie ? 1 : 0);
        vm.Command("VOCB", m => { var c = CT(m); c.Linguistic.LearnVocab(w.Get(C2EWorld.HandId)?.Category ?? 1, w.Pointer.Name, c.Engine.Speech); });
        // URGE WRIT creature noun noun-strength verb verb-strength (Command_URGE @0045C950), from TARG; Event = the
        // script's event. SHOU/SIGN/TACT (types 0-2) take no creature or noun: strength, verb, strength; OWNR must be
        // valid (error 8, before the fetches); Stimulus::Process then sets the noun from TARG's category and offers
        // it to every creature that hears/sees/touches TARG (C2EWorld.Broadcast).
        vm.Command("URGE WRIT", m =>
        {
            var to = m.FetchAgent();
            int noun = m.FetchInt();
            float ns = m.FetchFloat();
            int verb = m.FetchInt();
            float vs = m.FetchFloat();
            if (to != null && C(C2ECaos.A(to)) is { } c)
            {
                var st = Anima.C2E.Life.Faculties.Stimulus.Urge(noun, ns, verb, vs, m.Targ is { } t ? C2ECaos.A(t).Id : 0);
                st.Event = m.Script?.Event ?? -1;
                c.Stimulate(st);
            }
        });
        for (int ty = 0; ty < 3; ty++)
        {
            int type = ty;
            vm.Command(new[] { "URGE SHOU", "URGE SIGN", "URGE TACT" }[ty], m =>
            {
                if (m.Owner == null) throw new CaosRunError(8, "URGE without OWNR");
                float ns = m.FetchFloat();
                int verb = m.FetchInt();
                float vs = m.FetchFloat();
                var st = Anima.C2E.Life.Faculties.Stimulus.Urge(-1, ns, verb, vs, m.Targ is { } t ? C2ECaos.A(t).Id : 0);
                st.Type = type;
                st.Event = m.Script?.Event ?? -1;
                w.Broadcast(st);
            });
        }
        // SWAY @0045CAC0 / ORDR @0045CC50 (sub-index 0-3 = SHOU, SIGN, TACT, WRIT): SWAY is 4 x (stimulus chemical, amount), from
        // OWNR (a null OWNR is run error 8, checked before the fetches; WRIT takes the creature first and skips that check);
        // ORDR is a sentence, from TARG (no check). Event = the script's classifier event & 0xFFFF. Then Stimulus::Process(true):
        // types 0-2 broadcast (C2EWorld.Broadcast), WRIT (type 3) only reaches that creature.
        for (int ty = 0; ty < 4; ty++)
        {
            int type = ty;
            string suffix = new[] { " SHOU", " SIGN", " TACT", " WRIT" }[ty];
            void Send(CaosMachine m, Anima.C2E.Life.Faculties.Stimulus st, ICaosAgent? to)
            {
                st.Type = type;
                st.Event = (m.Script?.Event ?? 0) & 0xffff;
                if (type != 3) { w.Broadcast(st); return; }
                if (to != null && C(C2ECaos.A(to)) is { } c) { st.To = C2ECaos.A(to).Id; c.Stimulate(st); }
            }
            vm.Command("SWAY" + suffix, m =>
            {
                ICaosAgent? to = type == 3 ? m.FetchAgent() : null;
                if (type != 3 && m.Owner == null) throw new CaosRunError(8, "SWAY without OWNR");
                var ch = new (int, float)[4];
                for (int k = 0; k < 4; k++) { int c = m.FetchInt(); ch[k] = (c, m.FetchFloat()); }
                Send(m, Anima.C2E.Life.Faculties.Stimulus.Sway(ch, m.Owner is { } o ? C2ECaos.A(o).Id : 0), to);
            });
            vm.Command("ORDR" + suffix, m =>
            {
                ICaosAgent? to = type == 3 ? m.FetchAgent() : null;
                string s = m.FetchString();
                Send(m, Anima.C2E.Life.Faculties.Stimulus.Order(s, m.Targ is { } t ? C2ECaos.A(t).Id : 0), to);
            });
        }
        // DIRN @0045BAD0: 0-3 or run error 0x55; SkeletalCreature::SetDirection @0042F590 stores the byte +0x139A
        // (Skeleton.Dir) and nothing else; a later pose string not starting with 'X' overwrites it. The terrarium's
        // walk facing is left or right: 2 (right) and 3 (left) also turn it.
        vm.Command("DIRN", m =>
        {
            int d = m.FetchInt();
            if (d is < 0 or > 3) throw new CaosRunError(0x55, $"DIRN {d}");
            var a = T(m);
            CT(m);
            if (!w.Bodies.TryGetValue(a.Id, out var b)) return;
            if (d >= 2) b.Facing = d == 2 ? 1 : -1;
            if (b.Skel != null) b.Skel.Dir = d;
        });
        // DIRN r-value @0045BB10: GetDirection @0042F5A0, the byte +0x139A
        vm.Int("DIRN", m =>
        {
            var a = T(m);
            CT(m);
            return w.Bodies.TryGetValue(a.Id, out var b) ? b.Skel?.Dir ?? (b.Facing < 0 ? 3 : 2) : 3;
        });

        // GAIT @0045BA90: n outside 0..15 is run error 0x54 (before the creature check); SkeletalCreature::SetGait @0042B540 =
        // SetAnimationString(gait n's string), the same as WalkGait's but no direction.
        vm.Command("GAIT", m =>
        {
            int g = m.FetchInt();
            if (g is < 0 or > 15) throw new CaosRunError(0x54, $"GAIT {g}");
            var c = CT(m);
            if (!w.Bodies.TryGetValue(T(m).Id, out var b)) return;
            b.WalkDir = 0;
            b.Anim = c.Gaits[g] is byte[] gs ? System.Text.Encoding.ASCII.GetString(gs).Split('\0')[0] : "";
            b.Skel?.SetAnimation(b.Anim);
        });
    }

    // CAOSMachine::GetCreatureTarg @004C7420: invalid TARG = ThrowInvalidAgentHandle(7) (our VM's Target), not a creature = 0x3E
    Anima.C2E.Life.Creature CT(CaosMachine m) => C(T(m)) ?? throw new CaosRunError(0x3E, "TARG is not a creature");
}
