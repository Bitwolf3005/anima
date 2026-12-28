using System;
using System.Collections.Generic;
using System.Text;
using Anima.C2E.Life.Biochemistry;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;
using BrainT = Anima.C2E.Life.Brain.Brain;
using BioT = Anima.C2E.Life.Biochemistry.Biochemistry;

namespace Anima.C2E.Life.Genetics{
    /// <summary>Resolves a receptor's (kind 0) or emitter's (kind 1) locus to a float, as
    /// Creature::GetLocusAddress does for anything that isn't on the organ itself.</summary>
    public delegate LocusRef LocusResolver(int kind, int organ, int tissue, int locus);

    /// <summary>
    /// Gene expression: every faculty's ReadFromGenome, ported literally.
    /// A pass runs when the creature is created (stage 0) and each time it ages.
    /// </summary>
    public static class Expression
    {
        static readonly float K255 = 1f / 255f;          // ___real_4_3ff78080808080808000
        static readonly float K248 = 1f / 248f;          // SVRule values
        static readonly float K124 = 1f / 124f;
        static readonly float K32 = 32f / 255f;
        static readonly double TwoPointTwo = 2.2f;       // a double holding 2.2f

        const double BaseLifeForce = 1000000.0;          // Organ::myBaseLifeForce
        static readonly float BaseAdpCost = 0.0078f;     // Organ::myBaseOrganADPCost
        const double AdpPerUnit = 0.1 / 255;             // double @005AC1F8
        static readonly float BodyRepairRate = Fp.FromBits(0x3D20A0A1);   // Organ::Organ

        /// <summary>SVRule::operandTypes: 2 = an array index (codon 0-7).</summary>
        static readonly int[] OperandTypes = { 0, 2, 2, 2, 2, 0, 1, 1, 1, 0, 0, 3, 3, 3, 0, 0 };

        // ------------------------------------------------------------------------------------
        // Brain (Brain::ReadFromGenome @00401790)
        // ------------------------------------------------------------------------------------

        /// <summary>SVRule::InitFromGenome @004096B0.</summary>
        static SVRule ReadRule(Genome g)
        {
            var r = new SVRule();
            for (int i = 0; i < SVRule.Length; i++)
            {
                int op = g.Codon(0, 0x44);
                int operand = g.Codon(0, 0xF);
                int value = g.Codon(0, OperandTypes[operand] == 2 ? 7 : 0xFF);
                float fv = (float)(value * (double)K248);
                r.Entries[i] = new SVRuleEntry(op, operand, value, fv > 1f ? 1f : fv);
            }
            return r;
        }

        public static string TokenName(uint tok)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                char c = (char)((tok >> (8 * i)) & 0xFF);
                if (c == '\0') break;
                sb.Append(c);
            }
            return sb.ToString();
        }

        static int Codon16(Genome g) { int a = g.Codon(); int b = g.Codon(); return a * 256 + b; }

        /// <summary>Lobe::Lobe(Genome&amp;) @00408750.</summary>
        static Lobe NewLobe(Genome g)
        {
            uint tok = g.Token();
            var l = new Lobe { Token = tok, Name = TokenName(tok) };
            l.UpdateTime = Codon16(g);
            l.X = Codon16(g);
            l.Y = Codon16(g);
            l.Width = g.Codon();
            l.Height = g.Codon();
            for (int i = 0; i < 3; i++) l.Colour[i] = (byte)g.Codon();
            l.WinnerTakesAll = g.Codon() != 0;           // winner-takes-all: the engine ignores it
            l.Tissue = g.Codon();
            l.RunInitEveryUpdate = g.Codon(0, 1) > 0;
            g.Codon(); g.Codon(); g.Codon();
            g.Token();
            l.InitRule = ReadRule(g);
            l.UpdateRule = ReadRule(g);
            int n = l.Width * l.Height;
            if (n == 0) throw new GenomeInitFailedException($"lobe {l.Name}: no neurons");
            if (n > 0xFE01) throw new GenomeInitFailedException($"lobe {l.Name}: {n} neurons");
            for (int i = 0; i < n; i++) l.Neurons.Add(new Neuron(i));
            l.Inputs = new float[n];
            l.Spare = l.Neurons[0].States;
            return l;
        }

        /// <summary>Tract::Tract(Genome&amp;, vector&lt;Lobe*&gt;&amp;) @00409FB0.</summary>
        static Tract NewTract(Genome g, BrainT brain, EngineState rng, int weakSize, int weakVar)
        {
            var t = new Tract { WeakSize = weakSize & 0xFF, WeakVar = weakVar & 0xFF };
            t.UpdateTime = Codon16(g);
            uint srcTok = g.Token();
            t.SrcMin = Codon16(g); t.SrcMax = Codon16(g); t.SrcDendrites = Codon16(g);
            uint dstTok = g.Token();
            t.DstMin = Codon16(g); t.DstMax = Codon16(g); t.DstDendrites = Codon16(g);
            t.Migrates = (g.Codon() & 0xFF) != 0;
            t.RandomWiring = (g.Codon() & 0xFF) != 0;
            t.SrcVar = g.Codon(0, 7);
            t.DstVar = g.Codon(0, 7);
            t.RunInitEveryUpdate = g.Codon(0, 1) > 0;
            g.Codon();
            g.Token();
            t.InitRule = ReadRule(g);
            t.UpdateRule = ReadRule(g);
            t.Name = $"{TokenName(srcTok)}->{TokenName(dstTok)}";
            Lobe? src = null, dst = null;
            foreach (Lobe l in brain.Lobes)                 // the last lobe with the token wins
            {
                if (l.Token == srcTok) src = l;
                if (l.Token == dstTok) dst = l;
            }
            if (src == null || dst == null) throw new GenomeInitFailedException($"tract {t.Name}: lobe missing");
            t.SrcLobe = src;
            t.DstLobe = dst;
            // InitNeuronLists @0040AD10
            for (int i = t.SrcMin; i <= t.SrcMax && i < src.Neurons.Count; i++) t.SrcNeurons.Add(src.Neurons[i]);
            for (int i = t.DstMin; i <= t.DstMax && i < dst.Neurons.Count; i++) t.DstNeurons.Add(dst.Neurons[i]);
            if (t.SrcNeurons.Count == 0 || t.DstNeurons.Count == 0)
                throw new GenomeInitFailedException($"tract {t.Name}: empty neuron range");
            if (t.SrcDendrites == 0 && t.DstDendrites == 0)
                throw new GenomeInitFailedException($"tract {t.Name}: no dendrites per neuron");
            var srcs = t.SrcNeurons;
            var dsts = t.DstNeurons;
            if (!t.Migrates)
            {
                if (t.SrcDendrites == 0 || t.DstDendrites == 0)
                    throw new GenomeInitFailedException($"tract {t.Name}: a fixed tract needs both counts");
                int si = 0, di = 0, i = 0;
                while (true)
                {
                    t.Dendrites.Add(new Dendrite(i, srcs[si], dsts[di]));
                    i++;
                    if (i % t.SrcDendrites == 0 && ++di == dsts.Count) di = 0;
                    if (i % t.DstDendrites == 0 && ++si == srcs.Count) si = 0;
                    if (!(i < 0xFE01 && (di != 0 || si != 0))) break;
                }
            }
            else
            {
                if (t.SrcDendrites > 0 && t.DstDendrites > 0)
                    throw new GenomeInitFailedException($"tract {t.Name}: a migrating tract needs one count 0");
                // per neuron of one side, `count` dendrites to random neurons of the other side.
                // The duplicate check passes one neuron as both ends, so it only ever fires for
                // a tract within one lobe. Which neuron: the engine's +4 slot (the source). With a
                // fixed destination that is the random pick (the engine's first branch); with a fixed
                // source it is the fixed neuron itself (the second branch), so the pick is
                // then refused always or never.
                bool fromDst = t.SrcDendrites == 0;
                List<Neuron> fixedSide = fromDst ? dsts : srcs, other = fromDst ? srcs : dsts;
                int key;
                if (fromDst)
                {
                    if (src.Neurons.Count <= t.DstDendrites) t.DstDendrites = src.Neurons.Count;
                    key = t.DstDendrites;
                }
                else
                {
                    if (dst.Neurons.Count <= t.SrcDendrites) t.SrcDendrites = dst.Neurons.Count;
                    key = t.SrcDendrites;
                }
                // Quirk.RandomConnectDuplicates fixed: check the real pair, so no two dendrites of
                // the tract join the same neurons (key <= the other side's size, so a pick is always left)
                bool pairs = rng.Quirks.Fixed(Quirk.RandomConnectDuplicates);
                bool Taken(Neuron nf, Neuron no) =>
                    pairs ? (fromDst ? t.DendriteExists(no, nf) : t.DendriteExists(nf, no))
                          : (fromDst ? t.DendriteExists(no, no) : t.DendriteExists(nf, nf));
                int i = 0;
                foreach (Neuron nf in fixedSide)
                {
                    int count = t.RandomWiring ? (((int)(rng.Next() >> 17) * key) >> 15) + 1 : key;
                    for (int c = 0; c < count; c++)
                    {
                        bool all = true;
                        foreach (Neuron x in other) if (!Taken(nf, x)) { all = false; break; }
                        if (all)    // every pick would be refused: the engine never leaves this loop
                            throw new GenomeInitFailedException($"tract {t.Name}: the engine would hang");
                        Neuron no;
                        while (true)
                        {
                            uint r = rng.Next();
                            no = other[unchecked((int)((r >> 17) * (uint)other.Count)) >> 15];
                            if (!Taken(nf, no)) break;
                        }
                        t.Dendrites.Add(fromDst ? new Dendrite(i, no, nf) : new Dendrite(i, nf, no));
                        i++;
                    }
                }
            }
            t.Reinforces = true;
            return t;
        }

        /// <summary>Brain::ReadFromGenome @00401790. <paramref name="weakSize"/> and
        /// <paramref name="weakVar"/> are Brain.catalogue's "Migration Parameters".</summary>
        public static void ReadBrain(BrainT brain, Genome g, EngineState rng, int weakSize = 5, int weakVar = 7)
        {
            g.Reset();
            while (g.GetGeneType(0, 0, 3, 0))
            {
                Lobe l = NewLobe(g);
                l.Id = brain.Lobes.Count > 0 ? brain.Lobes[brain.Lobes.Count - 1].Id + 1 : 0;
                brain.AddLobe(l);
                brain.Components.Add(l);
                if (l.Name == "driv")
                {
                    // knowledge: one entry per drive neuron; new entries come from an
                    // uninitialised local (0 here), then the ints are set
                    int n = l.Neurons.Count;
                    while (brain.KnowledgeList.Count < n) brain.KnowledgeList.Add(new Knowledge());
                    if (brain.KnowledgeList.Count > n) brain.KnowledgeList.RemoveRange(n, brain.KnowledgeList.Count - n);
                    for (int k = 0; k < n; k++)
                    {
                        Knowledge kn = brain.KnowledgeList[k];
                        kn.AttentionWinner = -1;
                        kn.DecisionWinner = -1;
                        brain.KnowledgeList[k] = kn;
                    }
                }
                if (brain.Lobes.Count == 0xFF) break;
            }
            g.Reset();
            while (g.GetGeneType(0, 2, 3, 0))
            {
                Tract t = NewTract(g, brain, rng, weakSize, weakVar);
                t.Id = brain.Tracts.Count > 0 ? brain.Tracts[brain.Tracts.Count - 1].Id + 1 : 0;
                brain.AddTract(t);
                brain.Components.Add(t);
                if (brain.Tracts.Count == 0xFF) break;
            }
            MsvcSort(brain.Components, (a, b) => a.UpdateTime < b.UpdateTime);
            foreach (BrainComponent c in brain.Components)
            {
                if (c is Lobe l) l.Initialise(rng);
                else ((Tract)c).Initialise(rng);
            }
            g.Reset();
            while (g.GetGeneType(2, 5, 9, 0))
                if (brain.Instincts.Count < 0xFF) brain.Instincts.Add(NewInstinct(g, brain));
        }

        /// <summary>Instinct::Instinct(Genome&amp;, Brain*) @00407E80.</summary>
        static Instinct NewInstinct(Genome g, BrainT brain)
        {
            var inst = new Instinct();
            for (int i = 0; i < 3; i++)
            {
                int tissue = g.Codon(), neuron = g.Codon();
                string name = "****";
                foreach (Lobe l in brain.Lobes)
                    if (l.Tissue == tissue - 1) { name = l.Name; break; }
                name = name == "decn" ? "verb" : name == "attn" ? "noun" : name;
                inst.Inputs[i] = (neuron, name);
            }
            inst.Action = NeuronOfScriptOffset(g.Codon());
            inst.Drive = g.Codon();
            inst.Reinforcement = (float)(g.Codon(0, 0xF8) * (double)K124 - 1.0);
            return inst;
        }

        /// <summary>The decision neuron of an action script offset ("Action Script To Neuron
        /// Mappings"), -1 if none: GetNeuronIdFromScriptOffset @00406770 (myNeuronMappings, the inverse of
        /// myScriptMappings; the catalogue's 14 entries are a permutation of 0..13).</summary>
        public static int NeuronOfScriptOffset(int offset) =>
            Array.IndexOf(MotorFaculty.ScriptMappings, offset);

        /// <summary>std::sort as compiled into engine.exe (_Sort @00405BB0, then
        /// _Insertion_sort_1 @00405D30 on the first 16 and _Unguarded_insert @00405CF0 for the
        /// rest). Not stable: components with equal update times end up in this exact order.</summary>
        public static void MsvcSort<T>(List<T> a, Func<T, T, bool> less)
        {
            void Sort(int f, int l)
            {
                while (l - f > 16)
                {
                    T x = a[f], y = a[f + (l - f) / 2], z = a[l - 1];
                    T piv = less(x, y) ? (less(y, z) ? y : (less(x, z) ? z : x))
                                       : (less(x, z) ? x : (less(y, z) ? z : y));
                    int i = f, j = l;
                    while (true)
                    {
                        while (less(a[i], piv)) i++;
                        j--;
                        while (less(piv, a[j])) j--;
                        if (j <= i) break;
                        (a[i], a[j]) = (a[j], a[i]);
                        i++;
                    }
                    int m = i;
                    if (m - f < l - m) { Sort(f, m); f = m; }
                    else { Sort(m, l); l = m; }
                }
            }
            void Insertion(int f, int l)
            {
                for (int k = f + 1; k < l; k++)
                {
                    T v = a[k];
                    if (less(v, a[f]))
                    {
                        for (int j = k; j > f; j--) a[j] = a[j - 1];
                        a[f] = v;
                    }
                    else
                    {
                        int j = k;
                        while (less(v, a[j - 1])) { a[j] = a[j - 1]; j--; }
                        a[j] = v;
                    }
                }
            }
            int n = a.Count;
            if (n <= 16) { Insertion(0, n); return; }
            Sort(0, n);
            Insertion(0, 16);
            for (int k = 16; k < n; k++)                     // _Unguarded_insert
            {
                T v = a[k];
                int j = k;
                while (less(v, a[j - 1])) { a[j] = a[j - 1]; j--; }
                a[j] = v;
            }
        }

        // ------------------------------------------------------------------------------------
        // Biochemistry (Biochemistry::ReadFromGenome @0040CD00)
        // ------------------------------------------------------------------------------------

        /// <summary>Half-life codon h -&gt; 0.5 ** (1 / 2.2 ** (h * 32/255)), 0 for h = 0.</summary>
        public static float DecayRate(int codon)
        {
            double x = (float)(codon * (double)K32);
            return x == 0 ? 0f : (float)Math.Pow(0.5, 1.0 / (float)Math.Pow(TwoPointTwo, x));
        }

        /// <summary>Organ::Organ @00416850 (the body organ keeps these values).</summary>
        static Organ NewOrgan()
        {
            float initial = (float)(BaseLifeForce * 0.5);
            var o = new Organ
            {
                InitialLifeForce = initial, ShortTermLifeForce = initial, LongTermLifeForce = initial,
                RepairRate = BodyRepairRate, EnergyCost = 0f,
                AtpDamage = (float)(initial * (double)(1f / 128f)), EnergyOk = true,
            };
            o.ClockRate.Value = 0.5f;
            o.LifeForce.Value = 0.5f;
            return o;
        }

        /// <summary>Organ::Init @00416990 (an organ gene's five codons, each /255).
        /// The engine's life-force clamp is inverted (<c>life &lt; 1 → 1</c>), so every organ starts at
        /// full life force; <paramref name="fixLife"/> (Quirk.OrganFullLifeForce) clamps at most 1 instead,
        /// as for ATP damage, so the gene's codon counts.</summary>
        internal static void OrganInit(Organ o, float clock, float repair, float life, float start, float atp, bool fixLife = false)
        {
            o.ClockRate.Value = clock;
            o.Clock = start;
            if (fixLife ? 1f < life : life < 1f) life = 1f;
            o.LifeForce.Value = life;
            o.RepairRate = repair;
            float initial = (float)(life * BaseLifeForce);
            o.InitialLifeForce = o.ShortTermLifeForce = o.LongTermLifeForce = initial;
            if (1f < atp) atp = 1f;
            o.AtpDamage = (float)(atp * (double)initial * K255);
        }

        /// <summary>Organ::InitFromGenome @00417380: receptors up to each reaction gene, the
        /// reaction (a reaction-rate receptor gets the index of the last reaction read in this
        /// pass), then the emitters (one with the same organ, tissue, locus and chemical is
        /// updated).</summary>
        static void OrganInitFromGenome(Organ o, Genome g, BioT bio)
        {
            g.Store();
            int last = -1;
            while (true)
            {
                g.Store2();
                while (g.GetGeneType(1, 0, 6, 0, 1, 2, 3))
                {
                    if (o.ReceptorCount == 0x80) break;
                    o.ReceptorCount++;
                    var r = new Receptor { Organ = g.Codon(0, 3), Tissue = g.Codon() };
                    if (r.Organ == 3) r.Tissue = last;
                    r.Locus = g.Codon();
                    r.Chemical = g.Codon();
                    r.Threshold = (float)(g.Codon() * (double)K255);
                    r.Nominal = (float)(g.Codon() * (double)K255);
                    r.Gain = (float)(g.Codon() * (double)K255);
                    r.Flags = g.Codon();
                    List<Receptor>? group = null;
                    foreach (var grp in o.ReceptorGroups)
                    {
                        Receptor h = grp[0];
                        if (h.Organ == r.Organ && h.Tissue == r.Tissue && h.Locus == r.Locus) { group = grp; break; }
                    }
                    if (group != null) group.Add(r);
                    else o.ReceptorGroups.Add(new List<Receptor> { r });
                }
                g.Restore2();
                if (!g.GetGeneType(1, 2, 6, 0, 3)) break;
                last = o.Reactions.Count;
                if (last == 0x7F) break;
                var rx = new Reaction();
                rx.R1Amount = g.Codon(1, 16); rx.R1 = g.Codon();
                rx.R2Amount = g.Codon(1, 16); rx.R2 = g.Codon();
                rx.P1Amount = g.Codon(1, 16); rx.P1 = g.Codon();
                rx.P2Amount = g.Codon(1, 16); rx.P2 = g.Codon();
                rx.Rate.Value = (float)(1.0 - g.Codon() * (double)K255);
                o.Reactions.Add(rx);
            }
            g.Restore();
            while (g.GetGeneType(1, 1, 6, 0, 3))
            {
                if (o.Emitters.Count == 0x80) break;
                int organ = g.Codon(0, 2), tissue = g.Codon(), locus = g.Codon(), chem = g.Codon();
                Emitter? e = null;
                foreach (Emitter x in o.Emitters)
                    if (x.Organ == organ && x.Tissue == tissue && x.Locus == locus && x.Chemical == chem) { e = x; break; }
                if (e == null)
                {
                    e = new Emitter { Organ = organ, Tissue = tissue, Locus = locus, Chemical = chem };
                    o.Emitters.Add(e);
                }
                e.Threshold = (float)(g.Codon() * (double)K255);
                e.Rate = (float)(1.0 / g.Codon(1, 255));
                e.Gain = (float)(g.Codon() * (double)K255);
                e.Flags = g.Codon();
            }
            g.Restore();
            // Organ::InitEnergyCost @00417F40
            int n = o.ReceptorCount + o.Emitters.Count + o.Reactions.Count;
            o.EnergyCost = (float)(n * AdpPerUnit + BaseAdpCost);
            bio.X14 = (float)((double)o.EnergyCost * o.ClockRate.Value);
        }

        /// <summary>Organ::GetLocusAddress @00417A50 / @00417AC0: organ loci (organ 2) are on
        /// this organ whatever the tissue; reaction loci (organ 3) are the rate of reaction
        /// `tissue` if it exists yet; anything else is the creature's.</summary>
        static LocusRef OrganLocus(Organ o, int kind, int organ, int tissue, int locus, LocusResolver creature, Locus invalid)
        {
            if (organ == 2)
            {
                if (locus == 0) return o.ClockRate;
                if (locus == 1) return o.RepairFactor;
                if (locus == 2) return kind == 0 ? o.InjuryLocus : o.LifeForce;
                return invalid;
            }
            if (organ == 3)
                return tissue >= 0 && tissue < o.Reactions.Count ? (LocusRef)o.Reactions[tissue].Rate : invalid;
            return creature(kind, organ, tissue, locus);
        }

        /// <summary>Organ::BindToLoci @00416A00.</summary>
        internal static void OrganBindToLoci(Organ o, LocusResolver creature, Locus invalid)
        {
            foreach (var grp in o.ReceptorGroups)
                foreach (Receptor r in grp)
                {
                    r.Target = OrganLocus(o, 0, r.Organ, r.Tissue, r.Locus, creature, invalid);
                    r.ClockRateReceptor = r.Organ == 2 && r.Locus == 0;
                }
            foreach (Emitter e in o.Emitters)
                e.Source = OrganLocus(o, 1, e.Organ, e.Tissue, e.Locus, creature, invalid);
        }

        /// <summary>Biochemistry::ReadFromGenome @0040CD00.</summary>
        public static void ReadBiochemistry(BioT bio, Genome g, LocusResolver creature, Locus invalid)
        {
            g.Reset();
            while (g.GetGeneType(1, 5, 6, 0, 3))
            {
                if (bio.NeuroEmitters.Count == 0x80) break;
                var codons = new (int, int)[3];
                for (int i = 0; i < 3; i++) { int t = g.Codon(); int l = g.Codon(); codons[i] = (t, l << 2); }
                NeuroEmitter? ne = null;
                foreach (NeuroEmitter x in bio.NeuroEmitters)
                    if (x.InputCodons[0] == codons[0] && x.InputCodons[1] == codons[1] && x.InputCodons[2] == codons[2]) { ne = x; break; }
                if (ne == null)
                {
                    ne = new NeuroEmitter();
                    for (int i = 0; i < 3; i++)
                    {
                        ne.InputCodons[i] = codons[i];
                        ne.Inputs[i] = creature(1, 0, codons[i].Item1, codons[i].Item2);   // vtable +30
                    }
                    bio.NeuroEmitters.Add(ne);
                }
                ne.SampleRate = (float)(g.Codon() * (double)K255);
                for (int i = 0; i < 4; i++)
                {
                    int c = g.Codon();
                    ne.Outputs[i] = (c, (float)(g.Codon() * (double)K255));
                }
            }
            g.Reset();
            while (g.GetGeneType(1, 3, 6, 0))
                for (int c = 0; c < 256; c++) bio.DecayRates[c] = DecayRate(g.Codon());
            g.Reset();
            while (g.GetGeneType(1, 4, 6, 0))
            {
                int c = g.Codon(), amount = g.Codon();
                bio.Concentrations[c] = (float)(amount * (double)K255);
            }
            g.Reset();
            var organs = bio.Organs;
            if (g.Stage == 0) organs.Add(NewOrgan());
            if (organs.Count == 0) return;
            OrganInitFromGenome(organs[0], g, bio);
            OrganBindToLoci(organs[0], creature, invalid);
            int k = 1, generation = 0;
            int maxGeneration = -1;                                    // fixed: past a generation gap
            if (bio.Quirks.Fixed(Quirk.OrganGenerationGap))
            {
                g.Reset();
                while (g.GetGeneType(3, 0, 1, 1)) maxGeneration = Math.Max(maxGeneration, g.Generation());
            }
            while (true)
            {
                bool found = false;
                g.Reset();
                while (g.GetGeneType(3, 0, 1, 1))
                {
                    if (organs.Count == 0x80) break;
                    if (g.Generation() != generation) continue;
                    found = true;
                    if (g.Stage == 0)
                    {
                        float[] v = new float[5];
                        for (int i = 0; i < 5; i++) v[i] = (float)(g.Codon() * (double)K255);
                        Organ o = NewOrgan();
                        OrganInit(o, v[0], v[1], v[2], v[3], v[4], bio.Quirks.Fixed(Quirk.OrganFullLifeForce));
                        organs.Add(o);
                        OrganInitFromGenome(o, g, bio);
                        OrganBindToLoci(o, creature, invalid);
                        k++;
                    }
                    else if (k < organs.Count)
                    {
                        OrganInitFromGenome(organs[k], g, bio);
                        OrganBindToLoci(organs[k], creature, invalid);
                        k++;
                    }
                }
                generation++;
                if (!found && generation > maxGeneration) return;
            }
        }

        // ------------------------------------------------------------------------------------
        // The other readers
        // ------------------------------------------------------------------------------------

        const int StimChemOffset = 107;                  // StimChemToBioChem @005E3044

        /// <summary>Stimulus::StimChemToBioChem: 255 = none, 0..107 -&gt; 148..255,
        /// 108..254 -&gt; 1..147.</summary>
        public static int StimChem(int raw) =>
            raw == 255 ? 0 : raw > StimChemOffset ? raw - StimChemOffset : raw + 148;

        /// <summary>SensoryFaculty::ReadFromGenome @00444810 + Stimulus::InitFromGenome
        /// @00433F10.</summary>
        public static void ReadSensory(SensoryFaculty s, Genome g)
        {
            g.Reset();
            while (g.GetGeneType(2, 0, 9, 0))
            {
                int i = g.Codon(0, 0x62);
                // the slot keeps what the last stimulus left in it (sender, event, ...)
                Stimulus st = s.Stimuli[i] ?? new Stimulus();
                st.NounStrength = (float)(g.Codon() * (double)K255);   // significance
                int n = g.Codon();
                st.Verb = n == 0xFF ? -1 : n;                // "input"
                st.VerbStrength = 0f;
                g.Codon();                               // intensity: discarded
                st.Features = g.Codon();
                for (int k = 0; k < 4; k++)
                {
                    int c = StimChem(g.Codon());
                    st.Chemicals[k] = (c, (float)(g.Codon(0, 0xF8) * (double)K124 - 1.0));
                }
                s.Stimuli[i] = st;
            }
        }

        /// <summary>ExpressiveFaculty::ReadFromGenome @00435E30.</summary>
        public static void ReadExpressive(ExpressiveFaculty e, Genome g)
        {
            g.Reset();
            while (g.GetGeneType(2, 8, 9, 0))
            {
                int i = g.Codon(0, 5);
                g.Codon();
                float weight = (float)(g.Codon() * (double)K255);
                for (int k = 0; k < ExpressiveFaculty.Drives; k++) e.DriveWeights[i, k] = 0f;
                int n = 0;
                for (int j = 0; j < 4; j++)
                {
                    int d = g.Codon(), amount = g.Codon(0, 0xF8);
                    if (d < 0x14)
                    {
                        n++;
                        e.DriveWeights[i, d] = (float)(amount * (double)K124 - 1.0);
                    }
                }
                if (n > 0) weight = (float)((double)weight / n);
                e.Weights[i] = weight;
            }
        }

        static readonly byte[] PoseDefault = Encoding.ASCII.GetBytes("112212212011200\0");
        static readonly byte[] GaitDefault = Encoding.ASCII.GetBytes("013014015016R\0");
        static readonly string[] PoseSets =
        {
            "?!X0123", "?X012345", "X0123", "X0123", "X0123", "X0123", "X0123", "X0123",
            "X0123", "X0123", "X0123", "X0123", "X0123", "X0123", "X0123",
        };

        /// <summary>The default pose (16 bytes) and gait (92 bytes) strings
        /// (SkeletalCreature::SetupDefaults).</summary>
        public static byte[] DefaultPose() => (byte[])PoseDefault.Clone();
        public static byte[] DefaultGait()
        {
            var a = new byte[0x5C];
            Array.Copy(GaitDefault, a, GaitDefault.Length);
            return a;
        }

        /// <summary>SkeletalCreature::ExpressParticularGenes @0042D130: the pose and gait
        /// genes (CreateSkeleton and the appearance genes are the host's).</summary>
        public static void ReadPosesGaits(byte[][] poses, byte[][] gaits, Genome g)
        {
            g.Reset();
            while (g.GetGeneType(2, 3, 9, 0))
            {
                byte[] p = poses[g.Codon()];
                for (int i = 0; i < 15; i++)
                {
                    int ch = g.Codon(0x20, 0x5A);
                    p[i] = PoseSets[i].IndexOf((char)ch) >= 0 ? (byte)ch : (byte)'X';
                }
                p[15] = 0;
            }
            g.Reset();
            while (g.GetGeneType(2, 4, 9, 0))
            {
                byte[] a = gaits[g.Codon(0, 0xF)];
                int n = 0;
                while (n < 8)
                {
                    int pose = g.Codon();
                    if (pose == 0) break;
                    byte[] digits = Encoding.ASCII.GetBytes(pose.ToString("D3"));
                    Array.Copy(digits, 0, a, n * 3, 3);
                    n++;
                }
                a[n * 3] = (byte)'R';
                a[n * 3 + 1] = 0;
            }
        }

        /// <summary>Creature::ReadFromGenome @0041A1B0, after the faculties: the genus gene's
        /// two 32-byte monikers (up to the first NUL) become the mother's and father's.</summary>
        public static void ReadGenus(CreatureState c, Genome g)
        {
            g.Reset();
            while (g.GetGeneType(2, 1, 9, 0))
            {
                g.Codon(0, 3);
                var b = new byte[64];
                for (int i = 0; i < 64; i++) b[i] = (byte)g.Codon();
                c.MotherMoniker = Cstr(b, 0);
                c.FatherMoniker = Cstr(b, 32);
            }
        }

        static string Cstr(byte[] b, int at)
        {
            int n = 0;
            while (n < 32 && b[at + n] != 0) n++;
            return Encoding.GetEncoding("ISO-8859-1").GetString(b, at, n);
        }
    }
}
