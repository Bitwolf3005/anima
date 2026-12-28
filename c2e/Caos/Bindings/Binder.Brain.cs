using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterBrain()
    {
        // BRN: DMPL @0045D1D0 -> Lobe::DumpLobe @004092C0 (id, +0x248 = the winning neuron, token, update time, x, y, w, h, r, g, b, tissue,
        // both rules, the neurons, the run-init byte), then "\0END DUMP"; bad index: run error 0x3A.
        vm.Command("BRN: DMPL", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "BRN: DMPL: no output stream");
            var br = CT(m).ClassicBrain; int i = m.FetchInt(); var o = m.Output;
            if (i < 0 || i >= br.Lobes.Count) throw new CaosRunError(0x3A, "BRN: DMPL: bad lobe");
            var l = br.Lobes[i];
            Raw(o, l.Id); Raw(o, l.Winner); Raw(o, unchecked((int)l.Token)); Raw(o, l.UpdateTime);
            Raw(o, l.X); Raw(o, l.Y); Raw(o, l.Width); Raw(o, l.Height);
            Raw(o, l.Colour[0]); Raw(o, l.Colour[1]); Raw(o, l.Colour[2]); Raw(o, l.Tissue);
            DumpRule(o, l.InitRule); DumpRule(o, l.UpdateRule);
            foreach (var nu in l.Neurons) DumpNeuron(o, nu);
            o.Append(l.RunInitEveryUpdate ? '\u0001' : '\0');
            o.Append("\0END DUMP");
        });
        // BRN: DMPT @0045D230 -> Tract::DumpTract @0040BF00 (id, update time, source lobe id, source min twice, dendrite byte,
        // destination lobe id, destination min twice, dendrite byte, migrate and random-wiring bytes, rules, dendrite count,
        // the dendrites, the run-init byte), then "\0END DUMP"; bad index: run error 0x3B.
        vm.Command("BRN: DMPT", m =>
        {
            if (m.Output == null) throw new CaosRunError(0x5E, "BRN: DMPT: no output stream");
            var br = CT(m).ClassicBrain; int i = m.FetchInt(); var o = m.Output;
            if (i < 0 || i >= br.Tracts.Count) throw new CaosRunError(0x3B, "BRN: DMPT: bad tract");
            var t = br.Tracts[i];
            Raw(o, t.Id); Raw(o, t.UpdateTime); Raw(o, t.SrcLobe.Id); Raw(o, t.SrcMin); Raw(o, t.SrcMin); o.Append((char)(t.SrcDendrites & 0xff));
            Raw(o, t.DstLobe.Id); Raw(o, t.DstMin); Raw(o, t.DstMin); o.Append((char)(t.DstDendrites & 0xff));
            o.Append(t.Migrates ? '\u0001' : '\0'); o.Append(t.RandomWiring ? '\u0001' : '\0');
            DumpRule(o, t.InitRule); DumpRule(o, t.UpdateRule);
            Raw(o, t.Dendrites.Count);
            foreach (var de in t.Dendrites) DumpDendrite(o, de);
            o.Append(t.RunInitEveryUpdate ? '\u0001' : '\0');
            o.Append("\0END DUMP");
        });
        vm.Command("BRN: DMPN", m =>
        {
            int l = m.FetchInt(), n = m.FetchInt();
            if (m.Output == null) throw new CaosRunError(0x5E, "BRN: DMPN: no output stream");
            var br = CT(m).ClassicBrain;
            if (l < 0 || l >= br.Lobes.Count || n < 0 || n >= br.Lobes[l].Neurons.Count)
                throw new CaosRunError(0x3C, "BRN: DMPN: bad lobe or neuron");
            DumpNeuron(m.Output, br.Lobes[l].Neurons[n]);
            m.Output.Append("\0END DUMP");
        });
        vm.Command("BRN: DMPD", m =>
        {
            int t = m.FetchInt(), d = m.FetchInt();
            if (m.Output == null) throw new CaosRunError(0x5E, "BRN: DMPD: no output stream");
            var br = CT(m).ClassicBrain;
            if (t < 0 || t >= br.Lobes.Count || t >= br.Tracts.Count || d < 0 || d >= br.Tracts[t].Dendrites.Count)   // Brain::DumpDendrite @00402C90 bounds-checks t against the LOBE list
                throw new CaosRunError(0x3D, "BRN: DMPD: bad tract or dendrite");
            var de = br.Tracts[t].Dendrites[d];
            Raw(m.Output, de.Id); Raw(m.Output, de.Src.Id); Raw(m.Output, de.Dst.Id);
            foreach (float w in de.Weights) RawF(m.Output, w);
            m.Output.Append("\0END DUMP");
        });
        // PLMD n file @0045B380: ofstream(file) (a bad name leaves the stream failed: nothing written), then
        // Brain::DumpAllDendrites(n) = tract n: count, each dendrite (id, src id, dst id, 8 weights), "\0END DUMP"
        // (bad n: nothing), then Biochemistry::DumpAllChemicals @0040D3A0: 256 x (decay rate, concentration), "\0END DUMP".
        vm.Command("PLMD", m =>
        {
            int n = m.FetchInt(); string file = m.FetchString();
            var c = CT(m); var o = new System.Text.StringBuilder();
            if (n >= 0 && n < c.ClassicBrain.Tracts.Count)
            {
                var t = c.ClassicBrain.Tracts[n];
                Raw(o, t.Dendrites.Count);
                foreach (var de in t.Dendrites)
                {
                    Raw(o, de.Id); Raw(o, de.Src.Id); Raw(o, de.Dst.Id);
                    foreach (float w in de.Weights) RawF(o, w);
                }
                o.Append("\0END DUMP");
            }
            for (int i = 0; i < 256; i++) { RawF(o, c.ClassicBiochemistry.DecayRates[i]); RawF(o, c.Biochemistry.Concentrations[i]); }
            o.Append("\0END DUMP");
            try { File.WriteAllBytes(file, o.ToString().Select(ch => (byte)ch).ToArray()); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        });
        // PLMU n file @0045B670: the same, read back. A tract whose dendrite count differs from the file's is left alone
        // (the stream then carries on after the count); reads past the end change nothing.
        vm.Command("PLMU", m =>
        {
            int n = m.FetchInt(); string file = m.FetchString();
            var c = CT(m);
            byte[] d;
            try { d = File.ReadAllBytes(file); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return; }
            int p = 0;
            bool Have(int k) => p + k <= d.Length;
            int I() { int v = BitConverter.ToInt32(d, p); p += 4; return v; }
            float F() { float v = BitConverter.ToSingle(d, p); p += 4; return v; }
            if (n >= 0 && n < c.ClassicBrain.Tracts.Count)
            {
                var t = c.ClassicBrain.Tracts[n];
                if (!Have(4)) return;
                if (I() == t.Dendrites.Count)
                {
                    foreach (var de in t.Dendrites)
                    {
                        if (!Have(4)) return; de.Id = I();
                        if (!Have(4)) return; de.Src.Id = I();
                        if (!Have(4)) return; de.Dst.Id = I();
                        for (int w = 0; w < 8 && Have(4); w++) de.Weights[w] = F();
                    }
                    if (Have(9)) p += 9;   // "\0END DUMP"
                }
            }
            for (int i = 0; i < 256; i++)
            {
                if (Have(4)) c.ClassicBiochemistry.DecayRates[i] = F();
                if (Have(4)) c.Biochemistry.Concentrations[i] = F();
            }
        });
        // DSEE @0045B0C0: App flag +0x9A (debug display of what creatures see); display only
        vm.Command("DSEE", m => { dsee = m.FetchInt() != 0; });

        vm.Command("MIND", m => { int n = m.FetchInt(); CT(m).Brain.Active = n != 0; });
        vm.Int("MIND", m => CT(m).Brain.Active ? 1 : 0);
        vm.Command("MOTR", m => { int n = m.FetchInt(); CT(m).Slots[Anima.C2E.Life.Creature.MotorSlot].Active = n != 0; });
        vm.Int("MOTR", m => CT(m).Slots[Anima.C2E.Life.Creature.MotorSlot].Active ? 1 : 0);
        vm.Command("SOUL", m =>
        {
            int n = m.FetchInt(), on = m.FetchInt();
            if (n is >= 0 and < 9) SoulSetter(CT(m), n)?.Invoke(on != 0);
        });
        vm.Int("SOUL", m =>
        {
            int n = m.FetchInt();
            return n is >= 0 and < 9 ? SoulGet(CT(m), n) : -1;
        });
        // CALG @0045B310: SensoryFaculty +0x2584 (the category algorithm array, 40 ints); the engine does no range check
        // (the array is read and written out of bounds), we run-error outside 0..39.
        vm.Command("CALG", m =>
        {
            int k = m.FetchInt(), alg = m.FetchInt();
            var c = CT(m);
            if (k is < 0 or >= Anima.C2E.Life.Faculties.SensoryFaculty.NumCategories) throw new CaosRunError(CaosRunError.Unsupported, $"CALG category {k}");
            c.Sensory.Algorithms[k] = alg;
        });
        vm.Int("CALG", m =>
        {
            int k = m.FetchInt();
            var c = CT(m);
            if (k is < 0 or >= Anima.C2E.Life.Faculties.SensoryFaculty.NumCategories) throw new CaosRunError(CaosRunError.Unsupported, $"CALG category {k}");
            return c.Sensory.Algorithms[k];
        });
        // STEP @0045AFE0: run one of TARG's 9 faculties' Update now (0..8, as in the faculty array); else nothing
        vm.Command("STEP", m =>
        {
            int i = m.FetchInt();
            if (i is >= 0 and < 9) CT(m).StepFaculty(i);
        });
        // INJR organ amount @0045C2F0: injure an organ (a bad index picks a random one with RandQD1) by amount * the organ's
        // initial life force (LocToLf) * 0.1. INS# @0045C530: instincts still to process. BVAR @0045C510: the variant (life +0x4c).
        // EXPR @0045BF00: the faculty at vtable +0x64 (the current facial expression).
        vm.Command("INJR", m =>
        {
            var c = CT(m);
            int o = m.FetchInt();
            float f = m.FetchFloat();
            var bio = c.ClassicBiochemistry;
            if (o < 0 || o >= bio.Organs.Count)
            {
                uint r = c.Engine.Next();
                o = (int)((r >> 17) * (uint)bio.Organs.Count) >> 15;
            }
            var org = bio.Organs[o];
            org.Injure(bio, (float)(f * org.InitialLifeForce * 0.1));
        });
        vm.Int("INS#", m => CT(m).ClassicBrain.Instincts.Count);
        vm.Int("BVAR", m => CT(m).Life.Variant);
        vm.Int("EXPR", m => CT(m).State.FacialExpression);
        // DECN @0045C7A0: the motor faculty's running decision (+0x18, a script offset; -1 none)
        vm.Int("DECN", m => CT(m).Motor.Decision);
        // ORGN @0045E020 / ORGI @0045E050 / ORGF @0045E0C0: TARG's biochemistry organs. Bad organ or index: ORGI -1, ORGF unset (we give 0).
        vm.Int("ORGN", m => CT(m).ClassicBiochemistry.Organs.Count);
        // DRV! @0045CEB0 -> Creature::GetHighestDrive @00419120: index of the first strictly highest of the 20 drive levels
        vm.Int("DRV!", m =>
        {
            var c = CT(m);
            int best = 0;
            for (int i = 1; i < 20; i++)
                if (c.GetDriveLevel(best) < c.GetDriveLevel(i)) best = i;
            return best;
        });
        vm.Int("ORGI", m =>
        {
            int o = m.FetchInt(), what = m.FetchInt();
            var bio = CT(m).ClassicBiochemistry;
            if (o < 0 || o >= bio.Organs.Count) return -1;
            var org = bio.Organs[o];
            return what switch { 0 => org.ReceptorCount, 1 => org.Emitters.Count, 2 => org.Reactions.Count, _ => -1 };
        });
        vm.Float("ORGF", m =>
        {
            int o = m.FetchInt(), what = m.FetchInt();
            var bio = CT(m).ClassicBiochemistry;
            if (o < 0 || o >= bio.Organs.Count) return 0f;
            var org = bio.Organs[o];
            return what switch
            {
                0 => org.ClockRate.Value, 1 => org.LifeForce.Value, 2 => org.RepairFactor.Value, 3 => org.InjuryLocus.Value,
                4 => org.InitialLifeForce, 5 => org.ShortTermLifeForce, 6 => org.LongTermLifeForce, 7 => org.RepairRate,
                8 => org.EnergyCost, 9 => org.AtpDamage, _ => 0f,
            };
        });
        // DOIN @0045B250: TARG's brain processes n steps with instincts on (SetWhetherToProcessInstincts true, Brain::Update n times,
        // then false); ADIN @0045B2A0 action noun-neuron reinforcement drive (reinforcement negated), Brain::AddInstinct.
        vm.Command("DOIN", m =>
        {
            var c = CT(m);
            int n = m.FetchInt();
            c.Brain.SetWhetherToProcessInstincts(true, c.Engine);
            for (; n > 0; n--) c.Brain.Update(c.Engine);
            c.Brain.SetWhetherToProcessInstincts(false, c.Engine);
        });
        vm.Command("ADIN", m =>
        {
            var c = CT(m);
            int action = m.FetchInt(), noun = m.FetchInt();
            float r = m.FetchFloat();
            int drive = m.FetchInt();
            c.ClassicBrain.AddInstinct(action, noun, -r, drive);
        });
    }

    static void Raw(System.Text.StringBuilder o, int v) { for (int k = 0; k < 4; k++) o.Append((char)((v >> (8 * k)) & 0xff)); }
    static void RawF(System.Text.StringBuilder o, float v) => Raw(o, BitConverter.SingleToInt32Bits(v));
    static void DumpNeuron(System.Text.StringBuilder o, Anima.C2E.Life.Brain.Neuron nu)
    {
        Raw(o, 0); Raw(o, nu.Id);   // first dword: Lobe +0x28c array, 0 in every lobe checked in DS
        foreach (float s in nu.States) RawF(o, s);
    }
    static void DumpDendrite(System.Text.StringBuilder o, Anima.C2E.Life.Brain.Dendrite de)
    {
        Raw(o, de.Id); Raw(o, de.Src.Id); Raw(o, de.Dst.Id);
        foreach (float w in de.Weights) RawF(o, w);
    }
    // SVRule::Dump @004097E0 (dump version 1.1): 16 lines of opcode, operand, value, float value as dwords
    static void DumpRule(System.Text.StringBuilder o, Anima.C2E.Life.Brain.SVRule r)
    {
        foreach (var e in r.Entries) { Raw(o, e.Opcode); Raw(o, e.Operand); Raw(o, e.Value); RawF(o, e.FloatValue); }
    }
    // the creature's update slots 0-8 (a replaced faculty is switched the same way as the classic one it replaces)
    Action<bool>? SoulSetter(Anima.C2E.Life.Creature c, int n) =>
        n >= 0 && n < Anima.C2E.Life.Creature.SlotCount ? v => c.Slots[n].Active = v : null;
    int SoulGet(Anima.C2E.Life.Creature c, int n) =>
        n >= 0 && n < Anima.C2E.Life.Creature.SlotCount ? (c.Slots[n].Active ? 1 : 0) : -1;
}
