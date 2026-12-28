using Anima.C2E.Life.Biochemistry;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;
using System.Text;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>A creature's records for the world save: the skeleton, body parts, brain, biochemistry and faculties.</summary>
public static class CreatureSave
{
    /// <summary>A loaded creature's record: the live state written over a copy of the record it was loaded from, the
    /// inverse of <see cref="CreatureImport.Apply"/> and SaveImport's skeleton restore. Brain and biochemistry lists
    /// take their length from the live creature (a later life stage's genes add to them). What the world doesn't model
    /// (body, limbs, body parts, neuroemitters) stays as copied.</summary>
    public static void Creature(C2EWorld w, long id, Rec record, Func<long, Ref?> agent)
    {
        var c = w.Creatures[id];
        var s = c.State;
        if (BlankFacultiesCheck) BlankCreature(record);
        var own = (Rec)record["creature"]!;
        if (record["body"] == null)
        {
            if (!w.Bodies.TryGetValue(id, out var b0) || b0.Skel is not { } k0 || w.Get(id) is not { } a0)
                throw new InvalidDataException($"CreatureSave.Creature: creature {id} has no skeleton");
            BodyParts(w, c, a0, b0, k0, record);
            record["normal_plane"] = a0.NormalPlane;
        }
        var f = ((List<object?>)own["faculties"]!).Select(x => ((Ref?)x)?.Target).ToList();   // SaveExport.Faculties order
        var floats = new FloatTargets();

        void To(Rec r, string key, long a)
        {
            if (!r.TryGetValue(key, out var was)) return;
            if (a != 0 || was is not Ref { Special: not 0 }) r[key] = a == 0 ? null : agent(a);
        }
        void Common(Rec r)      // fields of both SkeletalCreature and (not for every agent) Creature::OwnRead
        {
            Set(r, "mother_moniker", s.MotherMoniker); Set(r, "father_moniker", s.FatherMoniker);
            To(r, "it_agent", s.It);
            Flag(r, "introspective", s.Introspective);
            Set(r, "it_position", Vec(s.ItPosition.X, s.ItPosition.Y));
        }

        // SkeletalCreature
        Common(record);
        record["facial_expression"] = (int)(byte)s.FacialExpression;
        record["eye_state"] = (int)s.EyeState;
        record["muscle_energy_used"] = floats.Add(s.MuscleEnergyUsed, record, "muscle_energy_used");
        record["slope_up"] = floats.Add(s.SlopeUp, record, "slope_up");
        record["slope_down"] = floats.Add(s.SlopeDown, record, "slope_down");
        record["gait_loci"] = floats.Add(s.Gaits, record, "gait_loci");
        record["poses"] = ((List<object?>)record["poses"]!).Select((x, i) => (object?)(c.Poses[i] ?? (byte[])x!).ToArray()).ToList();
        record["gaits"] = ((List<object?>)record["gaits"]!).Select((x, i) => (object?)(c.Gaits[i] ?? (byte[])x!).ToArray()).ToList();
        if (w.Bodies.TryGetValue(id, out var body))
        {
            if (((Ref?)record["body"])?.Target is { } b) b["pregnancy_stage"] = body.PregnancyStage;
            if (own.ContainsKey("being_tracked")) Flag(own, "being_tracked", body.BeingTracked);
            Flag(record, "holding_hands", body.HoldingHands);
            Flag(record, "every_tick", body.HoldingHands);
            if (body.Skel is { } k)
            {
                record["direction"] = k.Dir;
                Flag(record, "down_leg", k.RightDown);
                record["down_foot"] = Vec(k.DownX, k.DownY);
                record["committed_up_foot2"] = Vec(k.PrevUpX, k.PrevUpY);
                record["committed_up_foot"] = Vec(k.PrevUpX, k.PrevUpY);     // the same +0x13B0, written twice
                record["committed_top"] = k.PrevTop;
                record["up_foot"] = Vec(k.UpX, k.UpY);
                record["bound"] = new List<object?> { k.Left, k.Top, k.Right, k.Bottom };
                record["extreme_points"] = k.Points.Select(p => (object?)Vec(p.x, p.y)).ToList();
                record["head_state"] = k.HeadEarState;
                Dress(record, k);       // before Positions: the hair part's image reads head.hair
                Positions(record, k);
                var (anim, cursor, target) = k.Saved;
                var pose = ((byte[])record["current_pose"]!).ToArray();
                pose[0] = (byte)('0' + k.PoseDir);
                for (int i = 0; i < 14; i++)
                    if (char.IsDigit((char)pose[i + 1]) || k.Notch[i] != 0) pose[i + 1] = (byte)('0' + k.Notch[i]);
                record["current_pose"] = pose;
                var to = ((byte[])record["target_pose"]!).ToArray();
                for (int i = 0; i < 15; i++)
                    if (!(target[i] == 'X' && to[i] == 0)) to[i] = (byte)target[i];
                record["target_pose"] = to;
                var buffer = ((byte[])record["animation"]!).ToArray();
                if (Text(buffer) != anim)
                {
                    int n = Encoding.Latin1.GetBytes(anim, 0, Math.Min(anim.Length, buffer.Length - 1), buffer, 0);
                    buffer[n] = 0;
                }
                record["animation"] = buffer;
                record["animation_pos"] = cursor;
                if (((Ref?)((List<object?>)record["limbs"]!)[0])?.Target is { } head)
                {
                    Flag(head, "mirror", k.HeadMirror);
                    head["head_image_count"] = k.HeadImageCount;
                }
            }
        }

        // Creature::OwnRead
        Common(own);
        own["invalid_locus"] = floats.Add(s.Invalid, own, "invalid_locus");
        own["drives"] = floats.Add(s.Drives, own, "drives");
        own["permanently_active"] = floats.Add(s.PermanentlyActive, own, "permanently_active");
        own["air_quality"] = floats.Add(s.AirQuality, own, "air_quality");
        own["crowdedness"] = floats.Add(s.Crowdedness, own, "crowdedness");
        own["floating"] = floats.Add(s.Floating, own, "floating");

        Sensory(c.Sensory, f[0]!, To);
        Brain(c.ClassicBrain, f[1]!, floats);
        Motor(c.Motor, f[2]!, floats);
        Linguistic(c.Linguistic, f[3]!);
        var rp = f[4]!; var r = c.Reproductive;
        Flag(rp, "active", r.Active); Flag(rp, "is_fertile", r.Fertile);
        rp["fertile"] = floats.Add(r.IAmFertile, rp, "fertile");
        rp["pregnant"] = floats.Add(r.IAmPregnant, rp, "pregnant");
        rp["become_fertile"] = floats.Add(r.BecomeFertile, rp, "become_fertile");
        rp["receptive"] = floats.Add(r.ReceptiveToSperm, rp, "receptive");
        rp["mutation_chance"] = floats.Add(r.ChanceOfMutation, rp, "mutation_chance");
        rp["mutation_degree"] = floats.Add(r.DegreeOfMutation, rp, "mutation_degree");
        var ex = f[5]!; Flag(ex, "active", c.Expressive.Active);
        var expressions = (List<object?>)ex["expressions"]!;
        for (int i = 0; i < expressions.Count; i++)
        {
            var e = (Rec)expressions[i]!;
            e["weight"] = c.Expressive.Weights[i];
            e["drives"] = ((List<object?>)e["drives"]!).Select((_, d) => (object?)c.Expressive.DriveWeights[i, d]).ToList();
        }
        Flag(f[6]!, "active", c.Music.Active);
        var lf = f[7]!; var l = c.Life;
        Flag(lf, "active", l.Active);
        lf["asleep"] = floats.Add(l.Asleep, lf, "asleep");
        lf["death_trigger"] = floats.Add(l.Die, lf, "death_trigger");
        lf["ageing_triggers"] = floats.Add(l.Ageing, lf, "ageing_triggers");
        lf["sex"] = l.Sex; lf["life_stage"] = l.Stage; lf["variant"] = l.Variant;
        lf["age_ticks"] = l.Age; lf["state"] = (int)l.State; Flag(lf, "born", l.Born);
        Biochemistry(c.ClassicBiochemistry, f[8]!, floats);
    }

    /// <summary>HAIR's state (CreatureHead +0x360) and WEAR's items (BodyPartOverlay +0x18; the first int of each
    /// layer's pair).</summary>
    internal static void Dress(Rec record, Skeleton k)
    {
        if (((Ref?)((List<object?>)record["limbs"]!)[0])?.Target is { } head) head["hair"] = k.Hair;
        foreach (var p in SaveFile.BodyParts(record))
        {
            if (((Ref?)p["overlay"])?.Target is not { } o) continue;
            var layers = (List<object?>)o["layers"]!;
            for (int l = 0; l < 4; l++)
                ((List<object?>)layers[l]!)[0] = k.Overlay((int)p["part"]!, l);
        }
    }

    /// <summary>Each body part's image top-left, as the skeleton has them: the body and the limb chains. The head's
    /// ears and hair stay as copied: the skeleton's ImgX/ImgY 14..16 are not what C2E saves there.</summary>
    internal static void Positions(Rec record, Skeleton k)
    {
        void Part(object? r)
        {
            if (((Ref?)r)?.Target is not { } p) return;
            int i = (int)p["part"]!;
            p["position"] = new List<object?> { k.ImgX[i], k.ImgY[i] };
            if (i < 14)
            {   // the notch +0x24C, the held view +0x250 and the image drawn: a load keeps them until a pose step
                var (view, frame) = i == 0 ? (k.HeadView, k.HeadImage) : k.Held(i);
                p["angle"] = k.Notch[i];
                p["pose"] = view;
                int image = (int)p["base_image"]! + frame;
                if (image < (int)p["image_count"]!) p["current_image"] = image;
            }
            if (p.TryGetValue("next", out var next)) Part(next);
        }
        Part(record["body"]);
        foreach (var l in (List<object?>)record["limbs"]!) Part(l);
        // the ears and hair have their own frames: CreatureHead::SetHeadImage @00421A70 (ears: view + 16×ear state;
        // hair: the other view base + 16×hair)
        if (((Ref?)((List<object?>)record["limbs"]!)[0])?.Target is not { } head) return;
        foreach (var r in (List<object?>)head["parts"]!)
            if (((Ref?)r)?.Target is { } p)
            {
                int image = (int)p["base_image"]! + ((int)p["part"]! < 16 ? k.HeadView + 16 * k.HeadEarState
                    : k.HeadViewFlat + 16 * (int)head["hair"]!);
                // a sprite without the ruffled frames (norn hair: 16 images): Sprite::SetBitmap rejects the frame, and
                // DS's load throws "out of range sprite" on a saved one, so the hair-0 frame
                p["current_image"] = image < (int)p["image_count"]! ? image : (int)p["base_image"]! + k.HeadViewFlat;
            }
    }

    /// <summary>Where each float a receptor or emitter can point at is written: filled as the records are.</summary>
    internal sealed class FloatTargets
    {
        readonly Dictionary<object, (Rec Owner, string Key, int Index)> _at = new(ReferenceEqualityComparer.Instance);

        public float Add(Locus locus, Rec owner, string key) { _at[locus] = (owner, key, -1); return locus.Value; }
        public List<object?> Add(Locus[] loci, Rec owner, string key) =>
            loci.Select((x, i) => { _at[x] = (owner, key, i); return (object?)x.Value; }).ToList();
        public List<object?> Add(float[] states, Rec owner, string key)
        {
            _at[states] = (owner, key, 0);
            return states.Select(v => (object?)v).ToList();
        }

        public FloatPtr To(LocusRef target)
        {
            if (target.IsNull) return new FloatPtr(null, "", -1, -1);
            if (!_at.TryGetValue((object?)target.Box ?? target.Array!, out var at))
                throw new InvalidDataException("CreatureSave.Creature: a locus that is not in the creature's record");
            return new FloatPtr(at.Owner, at.Key, target.Box != null ? at.Index : target.Index, -1);
        }
    }

    internal static string Text(byte[] b)
    {
        int n = Array.IndexOf(b, (byte)0);
        return Encoding.Latin1.GetString(b, 0, n < 0 ? b.Length : n);
    }

    internal static void Sensory(SensoryFaculty se, Rec e, Action<Rec, string, long> to)
    {
        Flag(e, "active", se.Active);
        object? Handle(object? was, long a)
        {
            var one = new Rec { ["a"] = was };
            to(one, "a", a);
            return one["a"];
        }
        e["category_agents"] = ((List<object?>)e["category_agents"]!).Select((was, i) => Handle(was, se.Known[i])).ToList();
        var stimuli = (List<object?>)e["stimuli"]!;
        for (int i = 0; i < stimuli.Count; i++)
        {
            var x = (Rec)stimuli[i]!; var st = se.Stimuli[i] ?? new Stimulus();   // a slot no gene filled
            x["gene"] = st.Gene; x["type"] = st.Type; x["event"] = st.Event;
            to(x, "from_", st.From); to(x, "to", st.To);
            x["noun_strength"] = st.NounStrength; x["verb_strength"] = st.VerbStrength;
            x["noun"] = st.Noun; x["verb"] = st.Verb; x["sentence"] = st.Sentence; x["features"] = st.Features;
            x["multiplier"] = st.Multiplier; Flag(x, "no_learning", st.NoLearning);
            x["chemicals"] = ((List<object?>)x["chemicals"]!)
                .Select((_, k) => (object?)new List<object?> { st.Chemicals[k].Item1, st.Chemicals[k].Item2 }).ToList();
        }
        var friends = (List<object?>)e["friends"]!;
        e["friends"] = se.Friends.Select((a, i) => Handle(i < friends.Count ? friends[i] : null, a)).ToList();
        e["friend_monikers"] = se.FriendMonikers.Select(m => (object?)m).ToList();
        e["friend_last_seen"] = se.FriendLastSeen.Select(t => (object?)t).ToList();
        e["added_friend_or_foe"] = (int)se.AddedFriendOrFoe;
        e["algorithms"] = se.Algorithms.Select(a => (object?)a).ToList();
    }

    internal static void Motor(MotorFaculty m, Rec e, FloatTargets floats)
    {
        e["active"] ??= m.Active ? 1 : 0;
        Flag(e, "active_again", m.Active);
        e["attention"] = m.LastAttention; e["decision"] = m.Decision;
        e["involuntary_running"] = m.Involuntary;
        e["forced_attention"] = m.ForcedAttention; e["forced_decision"] = m.ForcedDecision;
        var list = (List<object?>)e["involuntary"]!;
        for (int i = 0; i < list.Count; i++)
        {
            var x = (Rec)list[i]!;
            x["latency"] = (int)m.Latency[i];
            x["locus"] = floats.Add(m.Actions[i], x, "locus");
        }
    }

    internal static void Linguistic(LinguisticFaculty g, Rec e)
    {
        Flag(e, "active", g.Active);
        e["vocab"] = ((List<object?>)e["vocab"]!).Select((was, k) =>
        {
            var old = (List<object?>)was!;
            return (object?)g.Words[k].Select((word, i) =>
            {
                // voice_loaded is one byte in the engine's word, kept per word as copied
                var x = i < old.Count ? (Rec)old[i]! : new Rec { ["voice_loaded"] = g.VoiceLoaded ? 1 : 0 };
                x["word"] = word.Platonic; x["heard"] = word.Spoken; x["strength"] = word.Strength;
                return (object?)x;
            }).ToList();
        }).ToList();
        e["countdown"] = g.Countdown; e["heard_verb"] = g.HeardVerb; e["heard_noun"] = g.HeardNoun;
        e["heard_verb_strength"] = g.HeardVerbStrength; e["heard_noun_strength"] = g.HeardNounStrength;
    }

    internal static List<object?> Rule(SVRule rule) => rule.Entries
        .Select(x => (object?)new List<object?> { x.Opcode, x.Operand, x.Value, x.FloatValue }).ToList();

    internal static void Component(BrainComponent c, Rec e)
    {
        e["id"] = c.Id; e["update_time"] = c.UpdateTime;
        Flag(e, "run_init_always", c.RunInitEveryUpdate); Flag(e, "initialised", c.Initialised);
        e["init_rule"] = Rule(c.InitRule); e["update_rule"] = Rule(c.UpdateRule);
    }

    internal static void Brain(Anima.C2E.Life.Brain.Brain b, Rec e, FloatTargets floats)
    {
        e["active"] ??= b.Active ? 1 : 0;
        Flag(e, "active_again", b.Active);
        Flag(e, "processing_instincts", b.ProcessingInstincts);
        e["knowledge_drive"] = b.KnowledgeDrive;
        var lobes = GrowObjects((List<object?>)e["lobes"]!, b.Lobes.Count, BlankLobe, out var lobeRefs);
        var tracts = GrowObjects((List<object?>)e["tracts"]!, b.Tracts.Count, BlankTract, out var tractRefs);
        e["lobes"] = lobeRefs; e["tracts"] = tractRefs;
        for (int i = 0; i < lobes.Count; i++)
        {
            var l = b.Lobes[i]; var x = lobes[i];
            Component(l, x);
            x["winner"] = l.Winner; x["token"] = (int)l.Token; x["tissue"] = l.Tissue;
            x["x"] = l.X; x["y"] = l.Y; x["width"] = l.Width; x["height"] = l.Height;
            x["colour"] = l.Colour.Select(v => (object?)(int)v).ToList();
            if (x["name"] is not FixedText t || t.Chars.Split('\0')[0] != l.Name)
                x["name"] = new FixedText(l.Name.PadRight(5, '\0')[..5]);
            if (x["neurons"] is not List<object?>) x["neurons"] = new List<object?>();
            var neurons = Grow(x, "neurons", l.Neurons.Count, BlankNeuron);
            for (int n = 0; n < neurons.Count; n++)
            {
                neurons[n]["id"] = l.Neurons[n].Id;
                neurons[n]["states"] = floats.Add(l.Neurons[n].States, neurons[n], "states");
            }
            x["inputs"] = l.Inputs.Select(v => (object?)v).ToList();
        }
        for (int i = 0; i < tracts.Count; i++)
        {
            var t = b.Tracts[i]; var x = tracts[i];
            Component(t, x);
            Flag(x, "is_tract", t.Reinforces);
            x["name"] = t.Name;
            x["src"] = new Ref(lobes[b.Lobes.IndexOf(t.SrcLobe)], false);
            x["dst"] = new Ref(lobes[b.Lobes.IndexOf(t.DstLobe)], false);
            x["src_min"] = t.SrcMin; x["src_max"] = t.SrcMax; x["src_dendrites"] = t.SrcDendrites; x["src_var"] = t.SrcVar;
            x["dst_min"] = t.DstMin; x["dst_max"] = t.DstMax; x["dst_dendrites"] = t.DstDendrites; x["dst_var"] = t.DstVar;
            var src = t.SrcLobe.Neurons; var dst = t.DstLobe.Neurons;
            x["dendrites"] = t.Dendrites.Select(d => (object?)new Rec
            {
                ["weights"] = d.Weights.Select(v => (object?)v).ToList(),
                ["id"] = d.Id, ["src"] = src.IndexOf(d.Src), ["dst"] = dst.IndexOf(d.Dst),
            }).ToList();
            x["weak_ids"] = t.Weak.Select(d => (object?)d.Id).ToList();
            Flag(x, "migrates", t.Migrates); Flag(x, "random", t.RandomWiring);
            var reinforcement = (List<object?>)x["reinforcement"]!;
            for (int k = 0; k < 2; k++)
            {
                var from = k == 0 ? t.Reward : t.Punish; var to = (Rec)reinforcement[k]!;
                Flag(to, "enabled", from.Enabled);
                to["threshold"] = from.Threshold; to["rate"] = from.Rate; to["chemical"] = (int)from.Chemical;
            }
        }
        // components: lobe and tract references in the brain's update order
        var records = lobes.Concat(tracts).ToList();
        var order = b.Lobes.Cast<BrainComponent>().Concat(b.Tracts).ToList();
        e["components"] = b.Components.Select(x => (object?)new Ref(records[order.IndexOf(x)], false)).ToList();

        e["instincts"] = b.Instincts.Select(inst => (object?)New("Instinct",
            ("brain", new Ref(e, false)),
            ("inputs", inst.Inputs.Select(x => (object?)Fields(("neuron", x.Neuron), ("lobe", x.Lobe))).ToList()),
            ("action", inst.Action), ("drive", inst.Drive), ("reinforcement", inst.Reinforcement),
            ("x50", 0))).ToList();         // 0 in every saved creature
        e["knowledge"] = b.KnowledgeList
            .Select(k => (object?)new List<object?> { k.AttentionWinner, k.DecisionWinner, k.DecisionState }).ToList();
    }

    internal static void Biochemistry(Biochemistry bio, Rec e, FloatTargets floats)
    {
        Flag(e, "active", bio.Active);
        var chemicals = (List<object?>)e["chemicals"]!;
        for (int i = 0; i < chemicals.Count; i++)
        {
            var x = (Rec)chemicals[i]!;
            x["decay"] = bio.DecayRates[i]; x["concentration"] = bio.Concentrations[i];
        }
        // the 128 slots stay as copied: all zero in every saved creature, shipped genomes express none
        if (bio.NeuroEmitters.Count != 0) throw new NotSupportedException("CreatureSave.Creature: neuroemitters");
        var organs = GrowObjects((List<object?>)e["organs"]!, bio.Organs.Count, BlankOrgan, out var organRefs);
        e["organs"] = organRefs;
        var pointers = new List<(Rec Record, LocusRef Target)>();   // set once every organ's own loci are in
        for (int i = 0; i < organs.Count; i++)
        {
            var o = bio.Organs[i]; var x = organs[i];
            x["biochemistry"] = new Ref(e, false);
            x["clock_rate"] = floats.Add(o.ClockRate, x, "clock_rate");
            x["life_force"] = floats.Add(o.LifeForce, x, "life_force");
            x["repair_factor"] = floats.Add(o.RepairFactor, x, "repair_factor");
            x["injury"] = floats.Add(o.InjuryLocus, x, "injury");
            x["biotick_start"] = o.Clock; x["initial_life_force"] = o.InitialLifeForce;
            x["short_term_life_force"] = o.ShortTermLifeForce; x["long_term_life_force"] = o.LongTermLifeForce;
            x["repair_rate"] = o.RepairRate; x["energy_cost"] = o.EnergyCost; x["atp_damage"] = o.AtpDamage;
            Flag(x, "energy_ok", o.EnergyOk); x["receptor_count"] = o.ReceptorCount;
            var reactions = Grow(x, "reactions", o.Reactions.Count, BlankReaction);
            for (int k = 0; k < reactions.Count; k++)
            {
                var y = reactions[k]; var re = o.Reactions[k];
                y["r1"] = new List<object?> { re.R1Amount, re.R1 }; y["r2"] = new List<object?> { re.R2Amount, re.R2 };
                y["p1"] = new List<object?> { re.P1Amount, re.P1 }; y["p2"] = new List<object?> { re.P2Amount, re.P2 };
                y["rate"] = floats.Add(re.Rate, y, "rate");
            }
            var groups = (List<object?>)x["receptor_groups"]!;
            x["receptor_groups"] = o.ReceptorGroups.Select((group, g) =>
            {
                var receptors = GrowObjects(g < groups.Count ? (List<object?>)groups[g]! : new(), group.Count, BlankReceptor, out var refs);
                for (int k = 0; k < receptors.Count; k++)
                {
                    var y = receptors[k]; var re = group[k];
                    y["organ"] = re.Organ; y["tissue"] = re.Tissue; y["locus"] = re.Locus; y["chemical"] = re.Chemical;
                    y["threshold"] = re.Threshold; y["nominal"] = re.Nominal; y["gain"] = re.Gain; y["flags"] = re.Flags;
                    Flag(y, "clock_rate_receptor", re.ClockRateReceptor);
                    pointers.Add((y, re.Target));
                }
                return (object?)refs;
            }).ToList();
            var emitters = Grow(x, "emitters", o.Emitters.Count, BlankEmitter);
            for (int k = 0; k < emitters.Count; k++)
            {
                var y = emitters[k]; var em = o.Emitters[k];
                y["organ"] = em.Organ; y["tissue"] = em.Tissue; y["locus"] = em.Locus; y["chemical"] = em.Chemical;
                y["threshold"] = em.Threshold; y["rate"] = em.Rate; y["gain"] = em.Gain; y["flags"] = em.Flags;
                pointers.Add((y, em.Source));
            }
        }
        foreach (var (y, target) in pointers) y["locus_ref"] = floats.To(target);
    }

    /// <summary>A SkeletalCreature record with no template: every key the archive writes, apart from the agent's
    /// (<see cref="Agent"/>). <see cref="Creature"/> writes the live state over it.</summary>
    internal static void BlankCreature(Rec r)
    {
        foreach (var k in r.Keys.Where(k => k is not ("_class" or "agent" or "_id" or "_at")).ToList()) r.Remove(k);
        foreach (var k in ("every_tick holding_hands direction down_leg normal_plane animation_pos facial_expression head_state "
                           + "eye_state unused_1484 being_tracked introspective uninitialised_2a9c camera_shy near_pointer "
                           + "muscle_energy_used slope_up slope_down committed_top").Split(' ')) r[k] = 0;
        r["committed_top"] = 0f;
        foreach (var k in "down_foot up_foot committed_up_foot committed_up_foot2 it_position".Split(' ')) r[k] = Vec(0, 0);
        r["mother_moniker"] = r["father_moniker"] = "";
        r["body_parts"] = Several(17, () => Blank(null, "variant species base_image"));
        r["body"] = null;
        r["limbs"] = Several(6, () => null);
        r["current_pose"] = new byte[16];
        r["target_pose"] = new byte[16];
        r["animation"] = new byte[0x5c];
        r["bound"] = Several(4, () => 0f);
        r["extreme_points"] = Several(6, () => Vec(0, 0));
        r["poses"] = Several(256, () => new byte[16]);
        r["gaits"] = Several(16, () => new byte[0x5c]);
        r["gait_loci"] = null;
        r["it_agent"] = null;

        var own = Blank(null, "invalid_locus permanently_active air_quality crowdedness");
        own["drives"] = null;
        own["floating"] = null;
        own["faculties"] = BlankFaculties();
        r["creature"] = own;
    }

    /// <summary>The body, the six limb chains and the head's ears and hair, as CreateBodyPart @0042E340 builds them
    /// from the appearance genes and the part files. What the skeleton moves (positions, poses) DS redoes after a
    /// load (RemakeSkeletonAfterSerialisation).</summary>
    internal static void BodyParts(C2EWorld w, Creature c, Anima.C2E.World.Agent a, Body body, Skeleton k, Rec record)
    {
        if (w.BodyArt?.Body(c, body.SkelStage) is not { } d || w.BodyArt.Body(c, 0) is not { } born)
            throw new InvalidDataException($"CreatureSave.Creature: no body data for creature {a.Id}");
        var bases = new int[BodySprites.Parts];
        for (int p = 1; p < BodySprites.Parts; p++) bases[p] = bases[p - 1] + d.Images[p - 1];
        int total = bases[^1] + d.Images[^1];
        record["body_parts"] = Enumerable.Range(0, BodySprites.Parts).Select(p => (object?)Fields(
            ("variant", d.Look[p].Variant), ("species", d.Look[p].Species), ("base_image", bases[p]))).ToList();

        Rec Part(string cls, int p)
        {
            // the notch and the image within the part (the head's, ears and hair too: its view and image)
            bool head = p == 0 || p >= 14;
            int angle = k.Notch[head ? 0 : p];
            var held = head ? (view: k.HeadView, frame: k.HeadImage) : k.Held(p);
            int pose = held.view;
            int image = held.frame;
            return Fields(("_class", cls), ("plane", a.Plane), ("position", new List<object?> { k.ImgX[p], k.ImgY[p] }),
                ("camera_shy", 0), ("sprite", Fields(("x0", 2), ("name", c.State.Moniker + body.SkelStage + ".c16"), ("dir", 0))),
                ("absolute_base", bases[p]), ("current_image", bases[p] + image), ("pose_base", bases[p]),
                ("image_count", total), ("base_image", bases[p]), ("init_x40", bases[p]), ("link_ok", 0),
                ("clone_base", 0), ("clone_plane", 0),
                ("overlay_sprite", Fields(("x0", 5), ("name", $"over_{(char)('a' + p)}00a.c16"), ("dir", 0))),
                ("overlay_index", -1), ("anim", IntList(new int[100])), ("anim_length", 0), ("anim_pos", -1),
                ("frame_rate", 1), ("frame_counter", 0), ("width", d.W[p]), ("height", d.H[p]), ("linked", 1),
                ("alpha_on", 0), ("alpha", 0), ("angle", angle), ("pose", pose), ("clothes_part", p),
                ("genus", d.Look[p].Species), ("sex", c.Life.Sex), ("variant", d.Look[p].Variant), ("age", body.SkelStage),
                ("unused_274", 0), ("overlay", null), ("file_stem", born.Stem[p]), ("part", p),
                ("mirror", k.HeadMirror ? 1 : 0));
        }
        static Ref Own(Rec r)       // the overlay names the part itself
        {
            r["overlay"] = new Ref(Fields(("_class", "BodyPartOverlay"), ("image", new Ref(r, false)), ("name", ""),
                ("layers", Enumerable.Range(0, 4).Select(_ => (object?)new List<object?> { -1, -1 }).ToList())), true);
            return new Ref(r, true);
        }
        // 16 frames of (x0, y0, x1, y1); the head keeps the first pair only
        List<object?> Angles(Func<int, int, int> at, int n = 4) => Enumerable.Range(0, 16).Select(f => (object?)Enumerable
            .Range(0, 4).Select(i => (object?)(int)(byte)(i < n ? at(f, i) : 0)).ToList()).ToList();

        var trunk = Part("Body", 1);
        trunk["pregnancy_stage"] = body.PregnancyStage;
        trunk["joints"] = Enumerable.Range(0, 6).Select(j => (object?)Enumerable.Range(0, 16).Select(f =>
            (object?)new List<object?> { (int)(byte)d.Att[1][f][2 * j], (int)(byte)d.Att[1][f][2 * j + 1] }).ToList()).ToList();
        record["body"] = Own(trunk);

        var limbs = new List<object?>();
        var head = Part("CreatureHead", 0);
        head["angles"] = Angles((f, i) => d.Att[0][f][i], 2);
        head["next"] = null;
        var headRef = Own(head);
        head["parts"] = Enumerable.Range(14, 3).Select(p =>
        {
            var ear = Part("Limb", p);
            // x0, y0 as the head was laid out with (Skeleton.Built, the last limb read's); x1, y1 from the same read. DS
            // saves seen hold part 13's, ours 12's: the known ear difference on load; DS rereads them after a load
            ear["angles"] = Angles((f, i) => i < 2 ? k.Ear[p - 14][16 * i + f] : d.Att[12][f][i]);
            ear["next"] = null;
            return (object?)Own(ear);
        }).ToList();
        head["direction"] = head["pose"] is >= 12 ? 0 : head["pose"] is >= 8 ? 1 : k.Dir;
        head["hair"] = 0;
        head["head_image_count"] = k.HeadImageCount;
        limbs.Add(headRef);
        // the legs, arms and tail, each a chain
        foreach (var chain in new[] { new[] { 2, 3, 4 }, new[] { 5, 6, 7 }, new[] { 8, 9 }, new[] { 10, 11 }, new[] { 12, 13 } })
        {
            object? next = null;
            foreach (int p in Enumerable.Reverse(chain))   // not the C# 14 span Reverse (in place)
            {
                var limb = Part("Limb", p);
                limb["angles"] = Angles((f, i) => d.Att[p][f][i]);
                limb["next"] = next;
                next = Own(limb);
            }
            limbs.Add(next);
        }
        record["limbs"] = limbs;
        // the strings Creature writes the skeleton's notches and targets into
        record["current_pose"] = Encoding.Latin1.GetBytes(new string('0', 15) + "\0");
        record["target_pose"] = Encoding.Latin1.GetBytes(new string('X', 15) + "\0");
    }
}
