using System.Text.Json;
using Anima.C2E.Life.Biochemistry;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Game;

/// <summary>A DS creature's saved state (SaveExport "creature": skeletal, own, faculties)
/// onto a creature built from its genome, as the engine's Read methods leave it (DS Read draws no random
/// numbers and doesn't re-express the genome). Not saved, so set as Read/the ctors do: Lobe.Spare (neuron 0;
/// the first update resets it), Tract src/dst neuron lists (InitNeuronLists), WeakSize/WeakVar (catalogue,
/// kept from expression), StToLtRate 0, Emitter accumulator 0, Life NextStage = stage + 1 and Pending 0,
/// Linguistic VoiceStage -1 and an empty queue, Biochemistry X14 0, Brain ChemAwake/Asleep (catalogue).
/// Receptor and emitter targets: C2E saves archive-wide float-ref ids; here they are rebound by
/// (organ, tissue, locus) through the creature's GetLocusAddress, and <see cref="CheckRefs"/> checks that
/// this matches the saved ids one to one.</summary>
static class CreatureImport
{
    static float F(JsonElement e) => e.GetSingle();
    static int I(JsonElement e) => e.ValueKind == JsonValueKind.True ? 1 : e.ValueKind == JsonValueKind.False ? 0 : e.GetInt32();
    static bool B(JsonElement e) => I(e) != 0;
    static JsonElement P(JsonElement e, string k) => e.GetProperty(k);
    static float[] Fs(JsonElement e) => e.EnumerateArray().Select(F).ToArray();
    static void Loci(Locus[] l, JsonElement e) { var v = Fs(e); for (int i = 0; i < l.Length; i++) l[i].Value = v[i]; }

    static SVRule Rule(JsonElement e)
    {
        var r = new SVRule();
        int i = 0;
        foreach (var x in e.EnumerateArray())
            r.Entries[i++] = new SVRuleEntry(I(x[0]), I(x[1]), I(x[2]), F(x[3]));
        return r;
    }

    static void Component(BrainComponent c, JsonElement e)
    {
        c.Id = I(P(e, "id")); c.UpdateTime = I(P(e, "update_time")); c.RunInitEveryUpdate = B(P(e, "run_init_always"));
        c.Initialised = B(P(e, "initialised")); c.InitRule = Rule(P(e, "init_rule")); c.UpdateRule = Rule(P(e, "update_rule"));
    }

    static byte[] Hex(JsonElement e) => Convert.FromHexString(e.GetString() ?? "");

    /// <summary>The state onto <paramref name="c"/> (fresh from its genome). <paramref name="agent"/> maps a
    /// save UNID to our id (0 if none). Returns notes on what wasn't taken.</summary>
    public static List<string> Apply(Creature c, JsonElement j, Func<int, long> agent)
    {
        var notes = new List<string>();
        long Ref(JsonElement v) => v.ValueKind == JsonValueKind.Object && v.TryGetProperty("a", out var a) ? agent(a.GetInt32()) : 0;
        JsonElement sk = P(j, "skeletal"), own = P(j, "own"), fac = P(j, "faculties");
        var s = c.State;

        // SkeletalCreature
        s.MotherMoniker = P(sk, "mother_moniker").GetString() ?? "";
        s.FatherMoniker = P(sk, "father_moniker").GetString() ?? "";
        s.It = Ref(P(sk, "it_agent"));
        s.Introspective = B(P(sk, "introspective"));
        var ip = P(sk, "it_position"); s.ItPosition = new Vec2(F(ip[0]), F(ip[1]));
        s.FacialExpression = (byte)I(P(sk, "facial_expression"));
        s.EyeState = I(P(sk, "eye_state"));
        {   // the 0x5C buffer and the read position in it
            byte[] buf = Hex(P(sk, "animation"));
            int pos = Math.Clamp(I(P(sk, "animation_pos")), 0, buf.Length);
            int end = Array.IndexOf(buf, (byte)0, pos); if (end < 0) end = buf.Length;
            s.Animation = System.Text.Encoding.Latin1.GetString(buf, pos, end - pos);
        }
        int k = 0;
        foreach (var p in P(sk, "poses").EnumerateArray()) c.Poses[k++] = Hex(p);
        k = 0;
        foreach (var g in P(sk, "gaits").EnumerateArray()) c.Gaits[k++] = Hex(g);
        s.MuscleEnergyUsed.Value = F(P(sk, "muscle_energy_used"));
        s.SlopeUp.Value = F(P(sk, "slope_up")); s.SlopeDown.Value = F(P(sk, "slope_down"));
        Loci(s.Gaits, P(sk, "gait_loci"));

        // Creature::OwnRead
        s.Invalid.Value = F(P(own, "invalid_locus"));
        Loci(s.Drives, P(own, "drives"));
        s.PermanentlyActive.Value = F(P(own, "permanently_active"));
        s.AirQuality.Value = F(P(own, "air_quality")); s.Crowdedness.Value = F(P(own, "crowdedness"));
        Loci(s.Floating, P(own, "floating"));

        Sensory(c.Sensory, P(fac, "sensory"), Ref);
        Brain(c.ClassicBrain, P(fac, "brain"), notes);
        Motor(c.Motor, P(fac, "motor"));
        Linguistic(c.Linguistic, P(fac, "linguistic"));
        var rp = P(fac, "reproductive"); var r = c.Reproductive;
        r.Active = B(P(rp, "active")); r.Fertile = B(P(rp, "is_fertile"));
        r.IAmFertile.Value = F(P(rp, "fertile")); r.IAmPregnant.Value = F(P(rp, "pregnant"));
        r.BecomeFertile.Value = F(P(rp, "become_fertile")); r.ReceptiveToSperm.Value = F(P(rp, "receptive"));
        r.ChanceOfMutation.Value = F(P(rp, "mutation_chance")); r.DegreeOfMutation.Value = F(P(rp, "mutation_degree"));
        var ex = P(fac, "expressive"); c.Expressive.Active = B(P(ex, "active"));
        k = 0;
        foreach (var e in P(ex, "expressions").EnumerateArray())
        {
            c.Expressive.Weights[k] = F(P(e, "weight"));
            var d = Fs(P(e, "drives"));
            for (int i = 0; i < d.Length; i++) c.Expressive.DriveWeights[k, i] = d[i];
            k++;
        }
        c.Music.Active = B(P(P(fac, "music"), "active"));
        var lf = P(fac, "life"); var l = c.Life;
        l.Active = B(P(lf, "active"));
        l.Asleep.Value = F(P(lf, "asleep")); l.Die.Value = F(P(lf, "death_trigger"));
        Loci(l.Ageing, P(lf, "ageing_triggers"));
        l.Sex = I(P(lf, "sex")); l.Stage = I(P(lf, "life_stage")); l.Variant = I(P(lf, "variant"));
        l.Age = I(P(lf, "age_ticks")); l.State = (LifeState)I(P(lf, "state")); l.Born = B(P(lf, "born"));
        l.NextStage = l.Stage + 1; l.Pending = 0;                       // LifeFaculty::Read
        Biochemistry(c, P(fac, "biochemistry"), notes);
        c.Brain.Chemicals = c.Biochemistry.Concentrations;              // Brain::RegisterBiochemistry
        return notes;
    }

    static void Sensory(SensoryFaculty se, JsonElement e, Func<JsonElement, long> Ref)
    {
        se.Active = B(P(e, "active"));
        int k = 0;
        foreach (var a in P(e, "category_agents").EnumerateArray()) se.Known[k++] = Ref(a);
        k = 0;
        foreach (var x in P(e, "stimuli").EnumerateArray())
        {
            var st = new Stimulus
            {
                Gene = I(P(x, "gene")), Type = I(P(x, "type")), Event = I(P(x, "event")), From = Ref(P(x, "from_")),
                To = Ref(P(x, "to")), NounStrength = F(P(x, "noun_strength")), VerbStrength = F(P(x, "verb_strength")),
                Noun = I(P(x, "noun")), Verb = I(P(x, "verb")), Sentence = P(x, "sentence").GetString() ?? "",
                Features = I(P(x, "features")), Multiplier = F(P(x, "multiplier")), NoLearning = B(P(x, "no_learning")),
            };
            int i = 0;
            foreach (var ch in P(x, "chemicals").EnumerateArray()) st.Chemicals[i++] = (I(ch[0]), F(ch[1]));
            se.Stimuli[k++] = st;
        }
        se.Friends.Clear(); se.FriendMonikers.Clear(); se.FriendLastSeen.Clear();
        foreach (var f in P(e, "friends").EnumerateArray()) se.Friends.Add(Ref(f));
        foreach (var m in P(e, "friend_monikers").EnumerateArray()) se.FriendMonikers.Add(m.GetString() ?? "");
        foreach (var t in P(e, "friend_last_seen").EnumerateArray()) se.FriendLastSeen.Add(I(t));
        se.AddedFriendOrFoe = (byte)I(P(e, "added_friend_or_foe"));
        k = 0;
        foreach (var a in P(e, "algorithms").EnumerateArray()) se.Algorithms[k++] = I(a);
    }

    static void Motor(MotorFaculty m, JsonElement e)
    {
        m.Active = B(P(e, "active_again"));                             // read twice; the second wins
        m.LastAttention = I(P(e, "attention")); m.Decision = I(P(e, "decision"));
        m.Involuntary = I(P(e, "involuntary_running"));
        m.ForcedAttention = I(P(e, "forced_attention")); m.ForcedDecision = I(P(e, "forced_decision"));
        int k = 0;
        foreach (var x in P(e, "involuntary").EnumerateArray())
        {
            m.Latency[k] = (byte)I(P(x, "latency"));
            m.Actions[k].Value = F(P(x, "locus"));
            k++;
        }
    }

    static void Linguistic(LinguisticFaculty g, JsonElement e)
    {
        g.Active = B(P(e, "active"));
        int k = 0;
        foreach (var list in P(e, "vocab").EnumerateArray())
        {
            if (list.GetArrayLength() != g.Words[k].Count)
                throw new InvalidDataException($"vocab list {k}: {list.GetArrayLength()} words, ours {g.Words[k].Count} (LFE0001)");
            g.Words[k].Clear();
            foreach (var w in list.EnumerateArray())
            {
                g.Words[k].Add(new Word { Platonic = P(w, "word").GetString() ?? "", Spoken = P(w, "heard").GetString() ?? "",
                                          Strength = F(P(w, "strength")) });
                g.VoiceLoaded = B(P(w, "voice_loaded"));                // byte +24, overwritten per word
            }
            k++;
        }
        g.VoiceStage = -1;
        g.Queue.Clear();
        g.Countdown = I(P(e, "countdown"));
        g.HeardVerb = I(P(e, "heard_verb")); g.HeardNoun = I(P(e, "heard_noun"));
        g.HeardVerbStrength = F(P(e, "heard_verb_strength")); g.HeardNounStrength = F(P(e, "heard_noun_strength"));
    }

    static void Brain(Brain b, JsonElement e, List<string> notes)
    {
        var fresh = b.Lobes.ToDictionary(x => x.Name);
        var weak = b.Tracts.Count > 0 ? (b.Tracts[0].WeakSize, b.Tracts[0].WeakVar) : (5, 7);
        b.Active = B(P(e, "active_again"));
        b.ProcessingInstincts = B(P(e, "processing_instincts"));
        b.KnowledgeDrive = I(P(e, "knowledge_drive"));
        b.Lobes.Clear(); b.Tracts.Clear(); b.Components.Clear(); b.Instincts.Clear(); b.KnowledgeList.Clear();
        foreach (var x in P(e, "lobes").EnumerateArray())
        {
            var l = new Lobe();
            Component(l, x);
            l.Winner = I(P(x, "winner")); l.Token = P(x, "token").GetUInt32(); l.Tissue = I(P(x, "tissue"));
            l.X = I(P(x, "x")); l.Y = I(P(x, "y")); l.Width = I(P(x, "width")); l.Height = I(P(x, "height"));
            l.Colour = P(x, "colour").EnumerateArray().Select(v => (byte)I(v)).ToArray();
            l.Name = P(x, "name").GetString() ?? "";
            foreach (var n in P(x, "neurons").EnumerateArray())
            {
                var nn = new Neuron(I(P(n, "id")));
                Array.Copy(Fs(P(n, "states")), nn.States, 8);
                l.Neurons.Add(nn);
            }
            l.Inputs = Fs(P(x, "inputs"));
            l.Spare = l.Neurons.Count > 0 ? l.Neurons[0].States : new float[8];
            if (fresh.TryGetValue(l.Name, out var f)) l.WinnerTakesAll = f.WinnerTakesAll;
            else notes.Add("lobe not in the stage-0 brain (a later-stage gene; WinnerTakesAll left false)");
            b.AddLobe(l);
        }
        foreach (var x in P(e, "tracts").EnumerateArray())
        {
            var t = new Tract();
            Component(t, x);
            t.Reinforces = B(P(x, "is_tract"));
            t.Name = P(x, "name").GetString() ?? "";
            t.SrcLobe = b.Lobes[I(P(x, "src"))]; t.DstLobe = b.Lobes[I(P(x, "dst"))];
            t.SrcMin = I(P(x, "src_min")); t.SrcMax = I(P(x, "src_max")); t.SrcDendrites = I(P(x, "src_dendrites")); t.SrcVar = I(P(x, "src_var"));
            t.DstMin = I(P(x, "dst_min")); t.DstMax = I(P(x, "dst_max")); t.DstDendrites = I(P(x, "dst_dendrites")); t.DstVar = I(P(x, "dst_var"));
            // Tract::InitNeuronLists @0040AD10: min..max inclusive, up to the lobe's size
            for (int i = t.SrcMin; i <= t.SrcMax && i < t.SrcLobe.Neurons.Count; i++) t.SrcNeurons.Add(t.SrcLobe.Neurons[i]);
            for (int i = t.DstMin; i <= t.DstMax && i < t.DstLobe.Neurons.Count; i++) t.DstNeurons.Add(t.DstLobe.Neurons[i]);
            int ns = t.SrcLobe.Neurons.Count, nd = t.DstLobe.Neurons.Count;
            foreach (var d in P(x, "dendrites").EnumerateArray())
            {
                var dd = new Dendrite(I(P(d, "id")), t.SrcLobe.Neurons[Math.Clamp(I(P(d, "src")), 0, ns - 1)],
                                      t.DstLobe.Neurons[Math.Clamp(I(P(d, "dst")), 0, nd - 1)]);
                Array.Copy(Fs(P(d, "weights")), dd.Weights, 8);
                t.Dendrites.Add(dd);
            }
            // the saved "weak" ids are the first dendrites' ids; Read looks each up by id
            foreach (var w in P(x, "weak_ids").EnumerateArray())
            {
                int id = I(w);
                var d = t.Dendrites.FirstOrDefault(z => z.Id == id);
                if (d != null) t.Weak.Add(d); else notes.Add($"tract {t.Name}: weak id {id} not found");
            }
            t.Migrates = B(P(x, "migrates")); t.RandomWiring = B(P(x, "random"));
            (t.WeakSize, t.WeakVar) = weak;
            t.StToLtRate = 0;
            int ri = 0;
            foreach (var rd in P(x, "reinforcement").EnumerateArray())
            {
                var dst = ri++ == 0 ? t.Reward : t.Punish;
                dst.Enabled = B(P(rd, "enabled")); dst.Threshold = F(P(rd, "threshold")); dst.Rate = F(P(rd, "rate"));
                dst.Chemical = (byte)I(P(rd, "chemical"));
            }
            b.AddTract(t);
        }
        foreach (var x in P(e, "components").EnumerateArray())
            b.Components.Add(x[0].GetString() == "lobe" ? b.Lobes[I(x[1])] : b.Tracts[I(x[1])]);
        foreach (var x in P(e, "instincts").EnumerateArray())
        {
            var inst = new Instinct();
            int i = 0;
            foreach (var inp in P(x, "inputs").EnumerateArray()) inst.Inputs[i++] = (I(P(inp, "neuron")), P(inp, "lobe").GetString() ?? "");
            inst.Action = I(P(x, "action")); inst.Drive = I(P(x, "drive")); inst.Reinforcement = F(P(x, "reinforcement"));
            b.Instincts.Add(inst);
        }
        foreach (var x in P(e, "knowledge").EnumerateArray())
            b.KnowledgeList.Add(new Knowledge { AttentionWinner = I(x[0]), DecisionWinner = I(x[1]), DecisionState = F(x[2]) });
    }

    static void Biochemistry(Creature c, JsonElement e, List<string> notes)
    {
        var bio = c.ClassicBiochemistry;
        bio.Active = B(P(e, "active")); bio.X14 = 0;
        int k = 0;
        foreach (var ch in P(e, "chemicals").EnumerateArray())
        {
            bio.DecayRates[k] = F(P(ch, "decay")); bio.Concentrations[k] = F(P(ch, "concentration"));
            k++;
        }
        bio.NeuroEmitters.Clear();
        if (I(P(e, "neuroemitter_count")) != 0) notes.Add("neuroemitters (float-ref inputs not mapped)");
        bio.Organs.Clear();
        LocusResolver resolve = c.GetLocusAddress;
        foreach (var x in P(e, "organs").EnumerateArray())
        {
            var o = new Organ();
            o.ClockRate.Value = F(P(x, "clock_rate")); o.LifeForce.Value = F(P(x, "life_force"));
            o.RepairFactor.Value = F(P(x, "repair_factor")); o.InjuryLocus.Value = F(P(x, "injury"));
            o.Clock = F(P(x, "biotick_start"));                         // +10, the biotick accumulator
            o.InitialLifeForce = F(P(x, "initial_life_force"));
            o.ShortTermLifeForce = F(P(x, "short_term_life_force")); o.LongTermLifeForce = F(P(x, "long_term_life_force"));
            o.RepairRate = F(P(x, "repair_rate")); o.EnergyCost = F(P(x, "energy_cost")); o.AtpDamage = F(P(x, "atp_damage"));
            o.EnergyOk = B(P(x, "energy_ok")); o.ReceptorCount = I(P(x, "receptor_count"));
            foreach (var rx in P(x, "reactions").EnumerateArray())
            {
                var r = new Reaction
                {
                    R1Amount = F(P(rx, "r1")[0]), R1 = I(P(rx, "r1")[1]), R2Amount = F(P(rx, "r2")[0]), R2 = I(P(rx, "r2")[1]),
                    P1Amount = F(P(rx, "p1")[0]), P1 = I(P(rx, "p1")[1]), P2Amount = F(P(rx, "p2")[0]), P2 = I(P(rx, "p2")[1]),
                };
                r.Rate.Value = F(P(rx, "rate"));
                o.Reactions.Add(r);
            }
            foreach (var g in P(x, "receptor_groups").EnumerateArray())
            {
                var grp = new List<Receptor>();
                foreach (var y in g.EnumerateArray())
                    grp.Add(new Receptor
                    {
                        Organ = I(P(y, "organ")), Tissue = I(P(y, "tissue")), Locus = I(P(y, "locus")), Chemical = I(P(y, "chemical")),
                        Threshold = F(P(y, "threshold")), Nominal = F(P(y, "nominal")), Gain = F(P(y, "gain")), Flags = I(P(y, "flags")),
                        ClockRateReceptor = B(P(y, "clock_rate_receptor")),
                    });
                o.ReceptorGroups.Add(grp);
            }
            foreach (var y in P(x, "emitters").EnumerateArray())
                o.Emitters.Add(new Emitter
                {
                    Organ = I(P(y, "organ")), Tissue = I(P(y, "tissue")), Locus = I(P(y, "locus")), Chemical = I(P(y, "chemical")),
                    Threshold = F(P(y, "threshold")), Rate = F(P(y, "rate")), Gain = F(P(y, "gain")), Flags = I(P(y, "flags")),
                    Accumulator = 0,                                    // not saved; the ctor zeroes it
                });
            bio.Organs.Add(o);
        }
        // targets by locus, after every organ exists (organ loci are locus targets too)
        foreach (var o in bio.Organs) Expression.OrganBindToLoci(o, resolve, c.State.Invalid);
        CheckRefs(c, e, notes);
    }

    /// <summary>The saved float-ref ids against our rebinding: within the creature, two receptors/emitters share
    /// a saved id exactly when they share our target.</summary>
    static void CheckRefs(Creature c, JsonElement e, List<string> notes)
    {
        var ours = new List<LocusRef>(); var ids = new List<int>();
        int k = 0;
        foreach (var x in P(e, "organs").EnumerateArray())
        {
            var o = c.ClassicBiochemistry.Organs[k++];
            int gi = 0;
            foreach (var g in P(x, "receptor_groups").EnumerateArray())
            {
                int ri = 0;
                foreach (var y in g.EnumerateArray()) { ids.Add(I(P(y, "locus_ref"))); ours.Add(o.ReceptorGroups[gi][ri++].Target); }
                gi++;
            }
            int ei = 0;
            foreach (var y in P(x, "emitters").EnumerateArray()) { ids.Add(I(P(y, "locus_ref"))); ours.Add(o.Emitters[ei++].Source); }
        }
        var byId = new Dictionary<int, LocusRef>();
        int bad = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            if (byId.TryGetValue(ids[i], out var t)) { if (!Same(t, ours[i])) bad++; }
            else byId[ids[i]] = ours[i];
        }
        var distinct = byId.Values.ToList();
        for (int i = 0; i < distinct.Count; i++)
            for (int j = i + 1; j < distinct.Count; j++)
                if (Same(distinct[i], distinct[j])) bad++;
        if (bad != 0) notes.Add($"locus binding: {bad} of {ids.Count} receptor/emitter targets disagree with the saved ids");
    }

    static bool Same(LocusRef a, LocusRef b) =>
        a.IsNull ? b.IsNull : !b.IsNull && (a.Box != null ? ReferenceEquals(a.Box, b.Box)
                                                          : ReferenceEquals(a.Array, b.Array) && a.Index == b.Index);
}
