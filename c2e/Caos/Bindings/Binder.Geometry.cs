using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    // Faculty switches (Faculty::SetActive @004364E0 = the flag at +8; IsActive reads it): MIND = brain (creature vtable +0x34),
    // MOTR = motor (+0x48), SOUL n = slot n of the faculty array (0-8; the slots we have are in update order; others do nothing / -1).
    bool dsee = false;   // DSEE: display flag only

    void RegisterGeometry()
    {
        // --- agent geometry and class lists
        // TTAR @00455F90: OWNR invalid = ThrowInvalidAgentHandle(8); FindByAreaAndFGS over OWNR's box (as ETCH), TARG =
        // rand() % count steps into the list, NULL if none
        vm.Command("TTAR", m =>
        {
            var me = (ScriptedAgent)(m.Owner ?? throw new CaosRunError(8, "TTAR without OWNR"));
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var o = me.A;
            double l = o.X, t = o.Y, r = o.X + o.W, b = o.Y + o.H;
            var list = h.FindByFgs(f, g, s).Where(x =>
            {
                var a = C2ECaos.A(x);
                return l <= a.X + a.W && t <= a.Y + a.H && a.X <= r && a.Y <= b;
            }).ToList();
            m.Targ = list.Count == 0 ? null : list[w.CrtRand() % list.Count];
        });
        // MOWS @004578B0: 1 if fewer than 14 agents are of class 2 6 1 (the hand's mouse-wheel-style count), else 0
        vm.Int("MOWS", _ => h.FindByFgs(2, 6, 1).Count() < 14 ? 1 : 0);
        // FLTX / FLTY @00454000 / @00454090: Agent +0xBD4 / +0xBD8 (the floating-relative position; -9876 when unset)
        vm.Float("FLTX", m => T(m).FloatX);
        vm.Float("FLTY", m => T(m).FloatY);
        // DISQ @00455980: squared distance between TARG's and the argument's GetCentre
        vm.Float("DISQ", m =>
        {
            var a = T(m);
            var b = C2ECaos.A(m.FetchAgent() ?? throw CaosRunError.NullHandle());
            float ax = (float)a.CentreX, ay = (float)a.CentreY, bx = (float)b.CentreX, by = (float)b.CentreY;
            return (by - ay) * (by - ay) + (bx - ax) * (bx - ax);
        });
        // UFTX / UFTY @0045BCF0 / @0045BD20: the creature's up foot (SkeletalCreature +0x13A4/+0x13A8)
        vm.Float("UFTX", m => { CT(m); return w.Bodies.TryGetValue(T(m).Id, out var b) && b.Skel is { } s ? s.UpX : 0f; });
        vm.Float("UFTY", m => { CT(m); return w.Bodies.TryGetValue(T(m).Id, out var b) && b.Skel is { } s ? s.UpY : 0f; });
        // AGNT @00454770: the agent with that UNID (the hand reads as the loaded save's pointer, as UNID), NULL if none
        vm.Agent("AGNT", m =>
        {
            int id = m.FetchInt();
            if (id == w.PointerUnid) return h.Of(C2EWorld.HandId);
            return w.Get(id) is { } a ? h.Of(a) : null;
        });
        // SEEN @0045B1C0: the creature's known agent for category i (sensory faculty's 40-slot vector), NULL outside 0..39
        vm.Agent("SEEN", m =>
        {
            var c = CT(m);
            int i = m.FetchInt();
            return i >= 0 && i < c.Sensory.Known.Length && w.Get(c.Sensory.Known[i]) is { } a ? h.Of(a) : null;
        });
        // PNXT @00451D70: TARG invalid = error 7; a compound agent: CompoundAgent::NextPart @004A6600 (n < 0 or past the
        // part table = 0, else the next present part id, -1 if none); anything else (n != 0) - 1
        vm.Int("PNXT", m =>
        {
            int n = m.FetchInt();
            var t = T(m);
            if (!IsCompound(t)) return (n != 0 ? 1 : 0) - 1;
            var ids = S(m).A.Parts.Keys.OrderBy(k => k).ToList();
            if (n < 0 || ids.Count == 0 || n >= ids[^1] + 1) return 0;
            foreach (int k in ids) if (k > n) return k;
            return -1;
        });
        // SPNL @0045BFD0: string, int, then GetCreatureTarg, float: Brain::SetInput (the lobe's first 4 characters)
        vm.Command("SPNL", m => { string lobe = m.FetchString(); int n = m.FetchInt(); var c = CT(m); float v = m.FetchFloat(); c.Brain.SetInput(lobe, n, v); });
        // BRN: SETN/SETD/SETL/SETT @0045D030..: ints, float, then GetCreatureTarg; Brain::Set* return false for a bad index/value
        // (errors 0x36-0x39). SETL/SETT: index 0-15 init rule, 16-31 update rule (other values accepted, ignored).
        vm.Command("BRN: SETN", m =>
        {
            int l = m.FetchInt(), n = m.FetchInt(), s = m.FetchInt(); float v = m.FetchFloat(); var c = CT(m);
            Anima.C2E.Life.Brain.Lobe? lobe = l >= 0 && l < c.ClassicBrain.Lobes.Count ? c.ClassicBrain.Lobes[l] : null;
            if (lobe == null || n < 0 || n >= lobe.Neurons.Count || s < 0 || s >= 8 || !(v >= -1f && v <= 1f))
                throw new CaosRunError(0x36, "BRN: SETN: bad lobe, neuron, state or value");
            lobe.Neurons[n].States[s] = v;
        });
        vm.Command("BRN: SETD", m =>
        {
            int t = m.FetchInt(), d = m.FetchInt(), w = m.FetchInt(); float v = m.FetchFloat(); var c = CT(m);
            Anima.C2E.Life.Brain.Tract? tract = t >= 0 && t < c.ClassicBrain.Tracts.Count ? c.ClassicBrain.Tracts[t] : null;
            if (tract == null || d < 0 || d >= tract.Dendrites.Count || w < 0 || w >= 8 || !(v >= -1f && v <= 1f))
                throw new CaosRunError(0x37, "BRN: SETD: bad tract, dendrite, weight or value");
            tract.Dendrites[d].Weights[w] = v;
        });
        vm.Command("BRN: SETL", m =>
        {
            int l = m.FetchInt(), i = m.FetchInt(); float v = m.FetchFloat(); var c = CT(m);
            if (l < 0 || l >= c.ClassicBrain.Lobes.Count || !Anima.C2E.Life.Brain.SVRule.SetComponentFloat(c.ClassicBrain.Lobes[l], i, v))
                throw new CaosRunError(0x38, "BRN: SETL: bad lobe or value");
        });
        vm.Command("BRN: SETT", m =>
        {
            int t = m.FetchInt(), i = m.FetchInt(); float v = m.FetchFloat(); var c = CT(m);
            if (t < 0 || t >= c.ClassicBrain.Tracts.Count || !Anima.C2E.Life.Brain.SVRule.SetComponentFloat(c.ClassicBrain.Tracts[t], i, v))
                throw new CaosRunError(0x39, "BRN: SETT: bad tract or value");
        });
        // BRN: DMPB @0045CFF0 (Brain::DumpSpec): "%d\0" lobes, "%d\0" tracts, "%d\0" per lobe (neurons*9+0x98), per tract
        // (dendrites*0x10+0x108), then "END DUMP V1.1". DMPN @0045D290 / DMPD: the binary records (Lobe::DumpNeuron
        // @00409420, Tract::DumpDendrite @0040C050) then "\0END DUMP". Binary bytes go out as chars 0-255.
        vm.Command("BRN: DMPB", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "BRN: DMPB: no output stream");
            var br = CT(m).ClassicBrain; var o = m.Output;
            o.Append(br.Lobes.Count).Append('\0').Append(br.Tracts.Count).Append('\0');
            foreach (var l in br.Lobes) o.Append(l.Neurons.Count * 9 + 0x98).Append('\0');
            foreach (var t in br.Tracts) o.Append(t.Dendrites.Count * 0x10 + 0x108).Append('\0');
            o.Append("END DUMP V1.1");
        });
    }
}
