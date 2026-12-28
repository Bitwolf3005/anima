using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Anima.C2E.Life.Biochemistry;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Life{
    /// <summary>
    /// A creature's whole state as bytes, so it can be saved, or move to another world (and
    /// another host). References (loci, dendrite ends, the spare neuron, the weak-dendrite
    /// list) are written as indices. The world's <see cref="EngineState"/> is not part of a
    /// creature, and neither is anything the host owns (body, scripts, position).
    /// </summary>
    public static class CreatureSerializer
    {
        const string Magic = "CRCORE";
        const int Version = 4;                // 2: whole stimulus slots; 3: speech, friends; 4: child slots

        public static byte[] Save(Creature c)
        {
            var ms = new MemoryStream();
            Save(c, ms);
            return ms.ToArray();
        }

        public static void Save(Creature c, Stream s)
        {
            var w = new BinaryWriter(s, Encoding.UTF8, true);
            w.Write(Magic); w.Write(Version);
            w.Write(c.GenomeData.Length); w.Write(c.GenomeData);
            w.Write(c.State.Self);
            var loci = Registry(c);
            var index = new Dictionary<Locus, int>(new RefEq<Locus>());
            for (int i = 0; i < loci.Count; i++) index[loci[i]] = i;

            WriteState(w, c);
            WriteBrain(w, c.ClassicBrain);
            WriteBiochemistry(w, c.ClassicBiochemistry, (r) => WriteRef(w, r, index, c.ClassicBrain));
            // every locus value, in registry order (after the organs, which own some of them)
            loci = Registry(c);
            w.Write(loci.Count);
            foreach (Locus l in loci) w.Write(l.Value);
            w.Flush();
        }

        public static Creature Load(byte[] data, EngineState engine, ICreatureHost host, long? newSelf = null) =>
            Load(new MemoryStream(data), engine, host, newSelf);

        /// <param name="s">Saved creature bytes.</param>
        /// <param name="engine">Engine state the creature reads.</param>
        /// <param name="host">World around the loaded creature.</param>
        /// <param name="newSelf">The loaded creature's host id, if not the saved one (a clone).</param>
        public static Creature Load(Stream s, EngineState engine, ICreatureHost host, long? newSelf = null)
        {
            var r = new BinaryReader(s, Encoding.UTF8, true);
            int version;
            if (r.ReadString() != Magic || ((version = r.ReadInt32()) != Version && version != 3))
                throw new InvalidDataException("not a creature-core save of this version");
            byte[] genome = r.ReadBytes(r.ReadInt32());
            long saved = r.ReadInt64(), self = newSelf ?? saved;
            Creature c = Creature.ForRestore(genome, self, engine, host);
            ReadState(r, c, version);
            ReadBrain(r, c.ClassicBrain);
            var pending = new List<(Action<LocusRef> set, int tag, int a, int b, int v)>();
            ReadBiochemistry(r, c.ClassicBiochemistry, set =>
            {
                int tag = r.ReadByte();
                int a = tag != 0 ? r.ReadInt32() : 0;
                int b = tag == 2 ? r.ReadInt32() : 0, v = tag == 2 ? r.ReadInt32() : 0;
                pending.Add((set, tag, a, b, v));
            });
            var loci = Registry(c);
            int n = r.ReadInt32();
            if (n != loci.Count) throw new InvalidDataException("locus count differs");
            foreach (Locus l in loci) l.Value = r.ReadSingle();
            foreach (var (set, tag, a, b, v) in pending)
                set(tag == 0 ? default : tag == 1 ? loci[a] : new LocusRef(c.ClassicBrain.Lobes[a].Neurons[b].States, v));
            return c;
        }

        /// <summary>Every Locus object of the creature, in a fixed order.</summary>
        static List<Locus> Registry(Creature c)
        {
            var l = new List<Locus>();
            var s = c.State;
            l.AddRange(s.Drives); l.Add(s.PermanentlyActive); l.AddRange(s.Floating);
            l.Add(s.AirQuality); l.Add(s.Crowdedness); l.Add(s.Invalid);
            l.Add(s.MuscleEnergyUsed); l.Add(s.SlopeUp); l.Add(s.SlopeDown); l.AddRange(s.Gaits);
            l.Add(c.Life.Asleep); l.Add(c.Life.Die); l.AddRange(c.Life.Ageing);
            var rp = c.Reproductive;
            l.Add(rp.IAmFertile); l.Add(rp.IAmPregnant); l.Add(rp.BecomeFertile);
            l.Add(rp.ReceptiveToSperm); l.Add(rp.ChanceOfMutation); l.Add(rp.DegreeOfMutation);
            l.AddRange(c.Motor.Actions);
            foreach (Organ o in c.ClassicBiochemistry.Organs)
            {
                l.Add(o.ClockRate); l.Add(o.LifeForce); l.Add(o.RepairFactor); l.Add(o.InjuryLocus);
                foreach (Reaction rx in o.Reactions) l.Add(rx.Rate);
            }
            return l;
        }

        static void WriteRef(BinaryWriter w, LocusRef r, Dictionary<Locus, int> index, Brain.Brain brain)
        {
            if (r.IsNull) { w.Write((byte)0); return; }
            if (r.Box != null)
            {
                if (!index.TryGetValue(r.Box, out int i)) throw new InvalidOperationException("a locus outside the creature");
                w.Write((byte)1); w.Write(i);
                return;
            }
            for (int li = 0; li < brain.Lobes.Count; li++)
                for (int ni = 0; ni < brain.Lobes[li].Neurons.Count; ni++)
                    if (ReferenceEquals(brain.Lobes[li].Neurons[ni].States, r.Array))
                    {
                        w.Write((byte)2); w.Write(li); w.Write(ni); w.Write(r.Index);
                        return;
                    }
            throw new InvalidOperationException("a neuron locus outside the brain");
        }

        // --- the creature and its simple faculties --------------------------------------------

        static void WriteState(BinaryWriter w, Creature c)
        {
            var s = c.State;
            w.Write(s.Family); w.Write(s.Genus); w.Write(s.Species);
            w.Write(s.It); w.Write(s.Introspective); w.Write(s.ItPosition.X); w.Write(s.ItPosition.Y);
            w.Write(s.FacialExpression); w.Write(s.EyeState); w.Write(s.Animation);
            w.Write(s.Moniker); w.Write(s.MotherMoniker); w.Write(s.FatherMoniker);
            w.Write(c.UpdatePhase); w.Write(c.Children.Count);
            foreach (var slot in c.Children)
            {
                w.Write(slot.Moniker);
                w.Write(slot.Genome?.Length ?? -1);
                if (slot.Genome != null) w.Write(slot.Genome);
            }
            foreach (byte[] p in c.Poses) w.Write(p);
            foreach (byte[] g in c.Gaits) w.Write(g);
            var life = c.Life;
            w.Write(life.Active); w.Write(life.Born); w.Write((int)life.State); w.Write(life.NextStage);
            w.Write(life.Sex); w.Write(life.Stage); w.Write(life.Variant); w.Write(life.Age); w.Write(life.Pending);
            w.Write(c.Reproductive.Active); w.Write(c.Reproductive.Fertile);
            var ex = c.Expressive;
            w.Write(ex.Active);
            for (int e = 0; e < ExpressiveFaculty.Expressions; e++)
            {
                w.Write(ex.Weights[e]);
                for (int d = 0; d < ExpressiveFaculty.Drives; d++) w.Write(ex.DriveWeights[e, d]);
            }
            w.Write(c.Music.Active);
            var m = c.Motor;
            w.Write(m.Active); w.Write(m.LastAttention); w.Write(m.Decision); w.Write(m.Involuntary);
            w.Write(m.ForcedAttention); w.Write(m.ForcedDecision);
            w.Write(m.Latency);
            foreach (int x in m.SmellCategories) w.Write(x);
            var g2 = c.Linguistic;
            w.Write(g2.Active); w.Write(g2.HeardVerb); w.Write(g2.HeardNoun);
            w.Write(g2.HeardVerbStrength); w.Write(g2.HeardNounStrength); w.Write(g2.Countdown);
            w.Write(g2.VoiceLoaded); w.Write(g2.VoiceStage);
            foreach (var list in g2.Words)
            {
                w.Write(list.Count);
                foreach (Word wd in list) { w.Write(wd.Platonic); w.Write(wd.Spoken); w.Write(wd.Strength); }
            }
            w.Write(g2.Queue.Count);
            foreach (Sentence st in g2.Queue) { w.Write(st.Text); w.Write(st.A); w.Write(st.B); w.Write(st.Shout); w.Write(st.Delay); }
            var se = c.Sensory;
            w.Write(se.Active);
            foreach (long h in se.Known) w.Write(h);
            foreach (int a in se.Algorithms) w.Write(a);
            w.Write(se.AddedFriendOrFoe);
            w.Write(se.Friends.Count);
            for (int i = 0; i < se.Friends.Count; i++)
            {
                w.Write(se.Friends[i]); w.Write(se.FriendMonikers[i]); w.Write(se.FriendLastSeen[i]);
            }
            for (int i = 0; i < SensoryFaculty.NumStimuli; i++)
            {
                Stimulus? st = se.Stimuli[i];
                w.Write(st != null);
                if (st == null) continue;
                w.Write(st.Gene); w.Write(st.Type); w.Write(st.Event); w.Write(st.From); w.Write(st.To);
                w.Write(st.NounStrength); w.Write(st.VerbStrength); w.Write(st.Noun); w.Write(st.Verb);
                w.Write(st.Sentence); w.Write(st.Features);
                foreach (var (ch, amt) in st.Chemicals) { w.Write(ch); w.Write(amt); }
                w.Write(st.Multiplier); w.Write(st.NoLearning);
            }
        }

        static void ReadState(BinaryReader r, Creature c, int version)
        {
            var s = c.State;
            s.Family = r.ReadByte(); s.Genus = r.ReadByte(); s.Species = r.ReadUInt16();
            s.It = r.ReadInt64(); s.Introspective = r.ReadBoolean();
            s.ItPosition = new Vec2(r.ReadSingle(), r.ReadSingle());
            s.FacialExpression = r.ReadByte(); s.EyeState = r.ReadInt32(); s.Animation = r.ReadString();
            s.Moniker = r.ReadString(); s.MotherMoniker = r.ReadString(); s.FatherMoniker = r.ReadString();
            c.UpdatePhase = r.ReadInt32();
            c.Children.Clear();
            if (version == 3) { string cm = r.ReadString(); if (cm.Length != 0) c.ChildMoniker = cm; }
            else
                for (int n = r.ReadInt32(), i = 0; i < n; i++)
                {
                    var slot = new Faculties.ChildSlot { Moniker = r.ReadString() };
                    int len = r.ReadInt32();
                    if (len >= 0) slot.Genome = r.ReadBytes(len);
                    c.Children.Add(slot);
                }
            for (int i = 0; i < c.Poses.Length; i++) c.Poses[i] = r.ReadBytes(c.Poses[i].Length);
            for (int i = 0; i < c.Gaits.Length; i++) c.Gaits[i] = r.ReadBytes(c.Gaits[i].Length);
            var life = c.Life;
            life.Active = r.ReadBoolean(); life.Born = r.ReadBoolean(); life.State = (LifeState)r.ReadInt32();
            life.NextStage = r.ReadInt32(); life.Sex = r.ReadInt32(); life.Stage = r.ReadInt32();
            life.Variant = r.ReadInt32(); life.Age = r.ReadInt32(); life.Pending = r.ReadInt32();
            c.Reproductive.Active = r.ReadBoolean(); c.Reproductive.Fertile = r.ReadBoolean();
            var ex = c.Expressive;
            ex.Active = r.ReadBoolean();
            for (int e = 0; e < ExpressiveFaculty.Expressions; e++)
            {
                ex.Weights[e] = r.ReadSingle();
                for (int d = 0; d < ExpressiveFaculty.Drives; d++) ex.DriveWeights[e, d] = r.ReadSingle();
            }
            c.Music.Active = r.ReadBoolean();
            var m = c.Motor;
            m.Active = r.ReadBoolean(); m.LastAttention = r.ReadInt32(); m.Decision = r.ReadInt32();
            m.Involuntary = r.ReadInt32(); m.ForcedAttention = r.ReadInt32(); m.ForcedDecision = r.ReadInt32();
            r.ReadBytes(m.Latency.Length).CopyTo(m.Latency, 0);
            for (int i = 0; i < m.SmellCategories.Length; i++) m.SmellCategories[i] = r.ReadInt32();
            var g2 = c.Linguistic;
            g2.Active = r.ReadBoolean(); g2.HeardVerb = r.ReadInt32(); g2.HeardNoun = r.ReadInt32();
            g2.HeardVerbStrength = r.ReadSingle(); g2.HeardNounStrength = r.ReadSingle(); g2.Countdown = r.ReadInt32();
            g2.VoiceLoaded = r.ReadBoolean(); g2.VoiceStage = r.ReadInt32();
            foreach (var list in g2.Words)
            {
                list.Clear();
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                    list.Add(new Word { Platonic = r.ReadString(), Spoken = r.ReadString(), Strength = r.ReadSingle() });
            }
            g2.Queue.Clear();
            int q = r.ReadInt32();
            for (int i = 0; i < q; i++)
                g2.Queue.AddLast(new Sentence { Text = r.ReadString(), A = r.ReadInt32(), B = r.ReadInt32(), Shout = r.ReadBoolean(), Delay = r.ReadInt32() });
            var se = c.Sensory;
            se.Active = r.ReadBoolean();
            for (int i = 0; i < se.Known.Length; i++) se.Known[i] = r.ReadInt64();
            for (int i = 0; i < se.Algorithms.Length; i++) se.Algorithms[i] = r.ReadInt32();
            se.AddedFriendOrFoe = r.ReadByte();
            se.Friends.Clear(); se.FriendMonikers.Clear(); se.FriendLastSeen.Clear();
            int nf = r.ReadInt32();
            for (int i = 0; i < nf; i++)
            {
                se.Friends.Add(r.ReadInt64()); se.FriendMonikers.Add(r.ReadString()); se.FriendLastSeen.Add(r.ReadInt32());
            }
            for (int i = 0; i < SensoryFaculty.NumStimuli; i++)
            {
                if (!r.ReadBoolean()) { se.Stimuli[i] = null; continue; }
                var st = new Stimulus
                {
                    Gene = r.ReadInt32(), Type = r.ReadInt32(), Event = r.ReadInt32(), From = r.ReadInt64(), To = r.ReadInt64(),
                    NounStrength = r.ReadSingle(), VerbStrength = r.ReadSingle(), Noun = r.ReadInt32(), Verb = r.ReadInt32(),
                    Sentence = r.ReadString(), Features = r.ReadInt32(),
                };
                for (int k = 0; k < 4; k++) st.Chemicals[k] = (r.ReadInt32(), r.ReadSingle());
                st.Multiplier = r.ReadSingle(); st.NoLearning = r.ReadBoolean();
                se.Stimuli[i] = st;
            }
        }

        // --- the brain ------------------------------------------------------------------------

        static void WriteRule(BinaryWriter w, SVRule rule)
        {
            foreach (SVRuleEntry e in rule.Entries) { w.Write(e.Opcode); w.Write(e.Operand); w.Write(e.Value); w.Write(e.FloatValue); }
        }

        static SVRule ReadRule(BinaryReader r)
        {
            var rule = new SVRule();
            for (int i = 0; i < SVRule.Length; i++)
                rule.Entries[i] = new SVRuleEntry(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadSingle());
            return rule;
        }

        static void WriteComponent(BinaryWriter w, BrainComponent c)
        {
            w.Write(c.Id); w.Write(c.UpdateTime); w.Write(c.RunInitEveryUpdate); w.Write(c.Initialised);
            WriteRule(w, c.InitRule); WriteRule(w, c.UpdateRule);
        }

        static void ReadComponent(BinaryReader r, BrainComponent c)
        {
            c.Id = r.ReadInt32(); c.UpdateTime = r.ReadInt32(); c.RunInitEveryUpdate = r.ReadBoolean();
            c.Initialised = r.ReadBoolean(); c.InitRule = ReadRule(r); c.UpdateRule = ReadRule(r);
        }

        static void WriteReinforcement(BinaryWriter w, ReinforcementDetails d)
        {
            w.Write(d.Enabled); w.Write(d.Threshold); w.Write(d.Rate); w.Write(d.Chemical);
        }

        static void ReadReinforcement(BinaryReader r, ReinforcementDetails d)
        {
            d.Enabled = r.ReadBoolean(); d.Threshold = r.ReadSingle(); d.Rate = r.ReadSingle(); d.Chemical = r.ReadByte();
        }

        static void WriteBrain(BinaryWriter w, Brain.Brain b)
        {
            w.Write(b.Active); w.Write(b.ProcessingInstincts); w.Write(b.KnowledgeDrive);
            w.Write(b.ChemAwake); w.Write(b.ChemAsleep);
            w.Write(b.Lobes.Count);
            foreach (Lobe l in b.Lobes)
            {
                WriteComponent(w, l);
                w.Write(l.Token); w.Write(l.Name); w.Write(l.Tissue); w.Write(l.X); w.Write(l.Y);
                w.Write(l.Width); w.Write(l.Height); w.Write(l.Colour); w.Write(l.Winner);
                w.Write(l.Neurons.Count);
                foreach (Neuron n in l.Neurons) { w.Write(n.Id); foreach (float f in n.States) w.Write(f); }
                foreach (float f in l.Inputs) w.Write(f);
                int spare = l.IndexOfSpare();
                w.Write(spare);
                if (spare < 0) foreach (float f in l.Spare) w.Write(f);
            }
            w.Write(b.Tracts.Count);
            foreach (Tract t in b.Tracts)
            {
                WriteComponent(w, t);
                w.Write(t.Name); w.Write(b.Lobes.IndexOf(t.SrcLobe)); w.Write(b.Lobes.IndexOf(t.DstLobe));
                foreach (int x in new[] { t.SrcMin, t.SrcMax, t.SrcDendrites, t.SrcVar, t.DstMin, t.DstMax, t.DstDendrites, t.DstVar, t.WeakSize, t.WeakVar })
                    w.Write(x);
                w.Write(t.Migrates); w.Write(t.RandomWiring); w.Write(t.Reinforces); w.Write(t.StToLtRate);
                WriteReinforcement(w, t.Reward); WriteReinforcement(w, t.Punish);
                w.Write(t.SrcNeurons.Count); foreach (Neuron n in t.SrcNeurons) w.Write(t.SrcLobe.Neurons.IndexOf(n));
                w.Write(t.DstNeurons.Count); foreach (Neuron n in t.DstNeurons) w.Write(t.DstLobe.Neurons.IndexOf(n));
                w.Write(t.Dendrites.Count);
                foreach (Dendrite d in t.Dendrites)
                {
                    w.Write(d.Id); w.Write(t.SrcLobe.Neurons.IndexOf(d.Src)); w.Write(t.DstLobe.Neurons.IndexOf(d.Dst));
                    foreach (float f in d.Weights) w.Write(f);
                }
                w.Write(t.Weak.Count); foreach (Dendrite d in t.Weak) w.Write(t.Dendrites.IndexOf(d));
            }
            w.Write(b.Components.Count);
            foreach (BrainComponent c in b.Components)
            {
                if (c is Lobe l) { w.Write((byte)0); w.Write(b.Lobes.IndexOf(l)); }
                else { w.Write((byte)1); w.Write(b.Tracts.IndexOf((Tract)c)); }
            }
            w.Write(b.Instincts.Count);
            foreach (Instinct i in b.Instincts)
            {
                foreach (var (n, lobe) in i.Inputs) { w.Write(n); w.Write(lobe); }
                w.Write(i.Action); w.Write(i.Drive); w.Write(i.Reinforcement);
            }
            w.Write(b.KnowledgeList.Count);
            foreach (Knowledge k in b.KnowledgeList) { w.Write(k.AttentionWinner); w.Write(k.DecisionWinner); w.Write(k.DecisionState); }
        }

        static void ReadBrain(BinaryReader r, Brain.Brain b)
        {
            b.Active = r.ReadBoolean(); b.ProcessingInstincts = r.ReadBoolean(); b.KnowledgeDrive = r.ReadInt32();
            b.ChemAwake = r.ReadInt32(); b.ChemAsleep = r.ReadInt32();
            int nl = r.ReadInt32();
            for (int k = 0; k < nl; k++)
            {
                var l = new Lobe();
                ReadComponent(r, l);
                l.Token = r.ReadUInt32(); l.Name = r.ReadString(); l.Tissue = r.ReadInt32();
                l.X = r.ReadInt32(); l.Y = r.ReadInt32(); l.Width = r.ReadInt32(); l.Height = r.ReadInt32();
                l.Colour = r.ReadBytes(3); l.Winner = r.ReadInt32();
                int nn = r.ReadInt32();
                for (int i = 0; i < nn; i++)
                {
                    var n = new Neuron(r.ReadInt32());
                    for (int v = 0; v < 8; v++) n.States[v] = r.ReadSingle();
                    l.Neurons.Add(n);
                }
                l.Inputs = new float[nn];
                for (int i = 0; i < nn; i++) l.Inputs[i] = r.ReadSingle();
                int spare = r.ReadInt32();
                if (spare >= 0) l.Spare = l.Neurons[spare].States;
                else { l.Spare = new float[8]; for (int v = 0; v < 8; v++) l.Spare[v] = r.ReadSingle(); }
                b.AddLobe(l);
            }
            int nt = r.ReadInt32();
            for (int k = 0; k < nt; k++)
            {
                var t = new Tract();
                ReadComponent(r, t);
                t.Name = r.ReadString(); t.SrcLobe = b.Lobes[r.ReadInt32()]; t.DstLobe = b.Lobes[r.ReadInt32()];
                t.SrcMin = r.ReadInt32(); t.SrcMax = r.ReadInt32(); t.SrcDendrites = r.ReadInt32(); t.SrcVar = r.ReadInt32();
                t.DstMin = r.ReadInt32(); t.DstMax = r.ReadInt32(); t.DstDendrites = r.ReadInt32(); t.DstVar = r.ReadInt32();
                t.WeakSize = r.ReadInt32(); t.WeakVar = r.ReadInt32();
                t.Migrates = r.ReadBoolean(); t.RandomWiring = r.ReadBoolean(); t.Reinforces = r.ReadBoolean();
                t.StToLtRate = r.ReadSingle();
                ReadReinforcement(r, t.Reward); ReadReinforcement(r, t.Punish);
                int ns = r.ReadInt32(); for (int i = 0; i < ns; i++) t.SrcNeurons.Add(t.SrcLobe.Neurons[r.ReadInt32()]);
                int nd = r.ReadInt32(); for (int i = 0; i < nd; i++) t.DstNeurons.Add(t.DstLobe.Neurons[r.ReadInt32()]);
                int nden = r.ReadInt32();
                for (int i = 0; i < nden; i++)
                {
                    var d = new Dendrite(r.ReadInt32(), t.SrcLobe.Neurons[r.ReadInt32()], t.DstLobe.Neurons[r.ReadInt32()]);
                    for (int v = 0; v < 8; v++) d.Weights[v] = r.ReadSingle();
                    t.Dendrites.Add(d);
                }
                int nw = r.ReadInt32(); for (int i = 0; i < nw; i++) t.Weak.Add(t.Dendrites[r.ReadInt32()]);
                b.AddTract(t);
            }
            int nc = r.ReadInt32();
            for (int k = 0; k < nc; k++)
            {
                byte kind = r.ReadByte();
                int i = r.ReadInt32();
                b.Components.Add(kind == 0 ? b.Lobes[i] : (BrainComponent)b.Tracts[i]);
            }
            int ni = r.ReadInt32();
            for (int k = 0; k < ni; k++)
            {
                var inst = new Instinct();
                for (int j = 0; j < 3; j++) inst.Inputs[j] = (r.ReadInt32(), r.ReadString());
                inst.Action = r.ReadInt32(); inst.Drive = r.ReadInt32(); inst.Reinforcement = r.ReadSingle();
                b.Instincts.Add(inst);
            }
            int nk = r.ReadInt32();
            for (int k = 0; k < nk; k++)
                b.KnowledgeList.Add(new Knowledge { AttentionWinner = r.ReadInt32(), DecisionWinner = r.ReadInt32(), DecisionState = r.ReadSingle() });
        }

        // --- biochemistry ---------------------------------------------------------------------

        static void WriteBiochemistry(BinaryWriter w, Biochemistry.Biochemistry bio, Action<LocusRef> writeRef)
        {
            w.Write(bio.Active); w.Write(bio.X14);
            for (int c = 0; c < 256; c++) { w.Write(bio.Concentrations[c]); w.Write(bio.DecayRates[c]); }
            w.Write(bio.NeuroEmitters.Count);
            foreach (NeuroEmitter ne in bio.NeuroEmitters)
            {
                w.Write(ne.SampleRate); w.Write(ne.Accumulator);
                for (int i = 0; i < 3; i++) { w.Write(ne.InputCodons[i].Tissue); w.Write(ne.InputCodons[i].Locus); writeRef(ne.Inputs[i]); }
                foreach (var (ch, amt) in ne.Outputs) { w.Write(ch); w.Write(amt); }
            }
            w.Write(bio.Organs.Count);
            foreach (Organ o in bio.Organs)
            {
                w.Write(o.Clock); w.Write(o.InitialLifeForce); w.Write(o.ShortTermLifeForce); w.Write(o.LongTermLifeForce);
                w.Write(o.RepairRate); w.Write(o.EnergyCost); w.Write(o.AtpDamage); w.Write(o.EnergyOk); w.Write(o.ReceptorCount);
                w.Write(o.Reactions.Count);
                foreach (Reaction rx in o.Reactions)
                {
                    w.Write(rx.R1Amount); w.Write(rx.R1); w.Write(rx.R2Amount); w.Write(rx.R2);
                    w.Write(rx.P1Amount); w.Write(rx.P1); w.Write(rx.P2Amount); w.Write(rx.P2);
                }
                w.Write(o.ReceptorGroups.Count);
                foreach (var grp in o.ReceptorGroups)
                {
                    w.Write(grp.Count);
                    foreach (Receptor rc in grp)
                    {
                        w.Write(rc.Organ); w.Write(rc.Tissue); w.Write(rc.Locus); w.Write(rc.Chemical);
                        w.Write(rc.Threshold); w.Write(rc.Nominal); w.Write(rc.Gain); w.Write(rc.Flags);
                        w.Write(rc.ClockRateReceptor);
                        writeRef(rc.Target);
                    }
                }
                w.Write(o.Emitters.Count);
                foreach (Emitter e in o.Emitters)
                {
                    w.Write(e.Organ); w.Write(e.Tissue); w.Write(e.Locus); w.Write(e.Chemical);
                    w.Write(e.Threshold); w.Write(e.Rate); w.Write(e.Accumulator); w.Write(e.Gain); w.Write(e.Flags);
                    writeRef(e.Source);
                }
            }
        }

        static void ReadBiochemistry(BinaryReader r, Biochemistry.Biochemistry bio, Action<Action<LocusRef>> readRef)
        {
            bio.Active = r.ReadBoolean(); bio.X14 = r.ReadSingle();
            for (int c = 0; c < 256; c++) { bio.Concentrations[c] = r.ReadSingle(); bio.DecayRates[c] = r.ReadSingle(); }
            int nne = r.ReadInt32();
            for (int k = 0; k < nne; k++)
            {
                var ne = new NeuroEmitter { SampleRate = r.ReadSingle(), Accumulator = r.ReadSingle() };
                for (int i = 0; i < 3; i++)
                {
                    ne.InputCodons[i] = (r.ReadInt32(), r.ReadInt32());
                    int j = i;
                    readRef(x => ne.Inputs[j] = x);
                }
                for (int i = 0; i < 4; i++) ne.Outputs[i] = (r.ReadInt32(), r.ReadSingle());
                bio.NeuroEmitters.Add(ne);
            }
            int no = r.ReadInt32();
            for (int k = 0; k < no; k++)
            {
                var o = new Organ
                {
                    Clock = r.ReadSingle(), InitialLifeForce = r.ReadSingle(), ShortTermLifeForce = r.ReadSingle(),
                    LongTermLifeForce = r.ReadSingle(), RepairRate = r.ReadSingle(), EnergyCost = r.ReadSingle(),
                    AtpDamage = r.ReadSingle(), EnergyOk = r.ReadBoolean(), ReceptorCount = r.ReadInt32(),
                };
                int nr = r.ReadInt32();
                for (int i = 0; i < nr; i++)
                    o.Reactions.Add(new Reaction
                    {
                        R1Amount = r.ReadSingle(), R1 = r.ReadInt32(), R2Amount = r.ReadSingle(), R2 = r.ReadInt32(),
                        P1Amount = r.ReadSingle(), P1 = r.ReadInt32(), P2Amount = r.ReadSingle(), P2 = r.ReadInt32(),
                    });
                int ng = r.ReadInt32();
                for (int g = 0; g < ng; g++)
                {
                    var grp = new List<Receptor>();
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        var rc = new Receptor
                        {
                            Organ = r.ReadInt32(), Tissue = r.ReadInt32(), Locus = r.ReadInt32(), Chemical = r.ReadInt32(),
                            Threshold = r.ReadSingle(), Nominal = r.ReadSingle(), Gain = r.ReadSingle(), Flags = r.ReadInt32(),
                            ClockRateReceptor = r.ReadBoolean(),
                        };
                        readRef(x => rc.Target = x);
                        grp.Add(rc);
                    }
                    o.ReceptorGroups.Add(grp);
                }
                int ne2 = r.ReadInt32();
                for (int i = 0; i < ne2; i++)
                {
                    var e = new Emitter
                    {
                        Organ = r.ReadInt32(), Tissue = r.ReadInt32(), Locus = r.ReadInt32(), Chemical = r.ReadInt32(),
                        Threshold = r.ReadSingle(), Rate = r.ReadSingle(), Accumulator = r.ReadSingle(),
                        Gain = r.ReadSingle(), Flags = r.ReadInt32(),
                    };
                    readRef(x => e.Source = x);
                    o.Emitters.Add(e);
                }
                bio.Organs.Add(o);
            }
        }

        sealed class RefEq<T> : IEqualityComparer<T> where T : class
        {
            public bool Equals(T? a, T? b) => ReferenceEquals(a, b);
            public int GetHashCode(T o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
    }
}
