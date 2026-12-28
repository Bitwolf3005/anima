using System.Text.Json.Nodes;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Game;

/// <summary>A creature's state written back in <see cref="SaveExport"/>'s "creature" schema, for the tick-0
/// round trip (`from-save --dump-creatures`; the script that compared the dump is gone, so it is a manual diff). It writes only what
/// <see cref="CreatureImport"/> takes, with the same keys, so a key the export has and this lacks is a field
/// the import drops. The skeletal "animation" buffer is written as "animation_text" (the string from the read position).</summary>
static class CreatureExport
{
    static JsonArray Arr<T>(IEnumerable<T> xs, Func<T, JsonNode?> f) { var a = new JsonArray(); foreach (var x in xs) a.Add(f(x)); return a; }
    static JsonArray Fs(IEnumerable<float> xs) => Arr(xs, v => JsonValue.Create(v));
    static JsonArray Loci(Locus[] l) => Fs(l.Select(x => x.Value));
    static string Hex(byte[]? b) => b == null ? "" : Convert.ToHexString(b).ToLowerInvariant();

    static JsonArray Rule(SVRule r) => Arr(r.Entries, e => new JsonArray(e.Opcode, e.Operand, e.Value, e.FloatValue));

    static void Component(JsonObject o, BrainComponent c)
    {
        o["id"] = c.Id; o["update_time"] = c.UpdateTime; o["run_init_always"] = c.RunInitEveryUpdate ? 1 : 0;
        o["initialised"] = c.Initialised ? 1 : 0; o["init_rule"] = Rule(c.InitRule); o["update_rule"] = Rule(c.UpdateRule);
    }

    /// <summary><paramref name="unid"/> maps our agent id to the save's UNID (null for none).</summary>
    public static JsonObject Dump(Creature c, Func<long, int?> unid, Body? body = null)
    {
        JsonNode? Ref(long id) => id != 0 && unid(id) is int u ? new JsonObject { ["a"] = u } : null;
        int B(bool b) => b ? 1 : 0;
        var s = c.State;
        var sk = new JsonObject
        {
            ["mother_moniker"] = s.MotherMoniker, ["father_moniker"] = s.FatherMoniker, ["it_agent"] = Ref(s.It),
            ["introspective"] = B(s.Introspective), ["it_position"] = new JsonArray((float)s.ItPosition.X, (float)s.ItPosition.Y),
            ["facial_expression"] = (int)s.FacialExpression, ["eye_state"] = s.EyeState, ["animation_text"] = s.Animation,
            ["poses"] = Arr(c.Poses, p => JsonValue.Create(Hex(p))), ["gaits"] = Arr(c.Gaits, p => JsonValue.Create(Hex(p))),
            ["muscle_energy_used"] = s.MuscleEnergyUsed.Value, ["slope_up"] = s.SlopeUp.Value, ["slope_down"] = s.SlopeDown.Value,
            ["gait_loci"] = Loci(s.Gaits),
        };
        if (body?.Skel is Skeleton k)
        {   // the walk's skeleton; bound and extreme points come from Layout, so they check the restore
            sk["direction"] = k.Dir; sk["down_leg"] = B(k.RightDown);
            sk["down_foot"] = new JsonArray(k.DownX, k.DownY); sk["up_foot"] = new JsonArray(k.UpX, k.UpY);
            sk["bound"] = new JsonArray(k.Left, k.Top, k.Right, k.Bottom);
            sk["extreme_points"] = Arr(k.Points, q => new JsonArray(q.x, q.y));
            sk["committed_up_foot2"] = new JsonArray(k.PrevUpX, k.PrevUpY); sk["committed_top"] = k.PrevTop;
        }
        var own = new JsonObject
        {
            ["invalid_locus"] = s.Invalid.Value, ["drives"] = Loci(s.Drives), ["permanently_active"] = s.PermanentlyActive.Value,
            ["air_quality"] = s.AirQuality.Value, ["crowdedness"] = s.Crowdedness.Value, ["floating"] = Loci(s.Floating),
        };

        var se = c.Sensory;
        var sensory = new JsonObject
        {
            ["active"] = B(se.Active), ["category_agents"] = Arr(se.Known, Ref),
            ["stimuli"] = Arr(se.Stimuli, st => st == null ? null : new JsonObject
            {
                ["gene"] = st.Gene, ["type"] = st.Type, ["event"] = st.Event, ["from_"] = Ref(st.From), ["to"] = Ref(st.To),
                ["noun_strength"] = st.NounStrength, ["verb_strength"] = st.VerbStrength, ["noun"] = st.Noun, ["verb"] = st.Verb,
                ["sentence"] = st.Sentence, ["features"] = st.Features, ["multiplier"] = st.Multiplier, ["no_learning"] = B(st.NoLearning),
                ["chemicals"] = Arr(st.Chemicals, ch => new JsonArray(ch.Chemical, ch.Amount)),
            }),
            ["friends"] = Arr(se.Friends, Ref), ["friend_monikers"] = Arr(se.FriendMonikers, m => JsonValue.Create(m)),
            ["friend_last_seen"] = Arr(se.FriendLastSeen, t => JsonValue.Create(t)), ["added_friend_or_foe"] = (int)se.AddedFriendOrFoe,
            ["algorithms"] = Arr(se.Algorithms, a => JsonValue.Create(a)),
        };

        var b = c.ClassicBrain;
        var brain = new JsonObject
        {
            ["active_again"] = B(b.Active), ["processing_instincts"] = B(b.ProcessingInstincts), ["knowledge_drive"] = b.KnowledgeDrive,
            ["lobes"] = Arr(b.Lobes, l =>
            {
                var o = new JsonObject();
                Component(o, l);
                o["winner"] = l.Winner; o["token"] = l.Token; o["tissue"] = l.Tissue;
                o["x"] = l.X; o["y"] = l.Y; o["width"] = l.Width; o["height"] = l.Height;
                o["colour"] = Arr(l.Colour, v => JsonValue.Create((int)v)); o["name"] = l.Name;
                o["neurons"] = Arr(l.Neurons, n => new JsonObject { ["id"] = n.Id, ["states"] = Fs(n.States) });
                o["inputs"] = Fs(l.Inputs);
                return o;
            }),
            ["tracts"] = Arr(b.Tracts, t =>
            {
                var o = new JsonObject();
                Component(o, t);
                o["is_tract"] = B(t.Reinforces); o["name"] = t.Name;
                o["src"] = b.Lobes.IndexOf(t.SrcLobe); o["dst"] = b.Lobes.IndexOf(t.DstLobe);
                o["src_min"] = t.SrcMin; o["src_max"] = t.SrcMax; o["src_dendrites"] = t.SrcDendrites; o["src_var"] = t.SrcVar;
                o["dst_min"] = t.DstMin; o["dst_max"] = t.DstMax; o["dst_dendrites"] = t.DstDendrites; o["dst_var"] = t.DstVar;
                o["dendrites"] = Arr(t.Dendrites, d => new JsonObject
                {
                    ["id"] = d.Id, ["src"] = t.SrcLobe.Neurons.IndexOf(d.Src), ["dst"] = t.DstLobe.Neurons.IndexOf(d.Dst), ["weights"] = Fs(d.Weights),
                });
                o["weak_ids"] = Arr(t.Weak, d => JsonValue.Create(d.Id));
                o["migrates"] = B(t.Migrates); o["random"] = B(t.RandomWiring);
                o["reinforcement"] = Arr(new[] { t.Reward, t.Punish }, r => new JsonObject
                {
                    ["enabled"] = B(r.Enabled), ["threshold"] = r.Threshold, ["rate"] = r.Rate, ["chemical"] = (int)r.Chemical,
                });
                return o;
            }),
            ["components"] = Arr(b.Components, x => x is Lobe l ? new JsonArray("lobe", b.Lobes.IndexOf(l)) : new JsonArray("tract", b.Tracts.IndexOf((Tract)x))),
            ["instincts"] = Arr(b.Instincts, i => new JsonObject
            {
                ["inputs"] = Arr(i.Inputs, p => new JsonObject { ["neuron"] = p.Neuron, ["lobe"] = p.Lobe }),
                ["action"] = i.Action, ["drive"] = i.Drive, ["reinforcement"] = i.Reinforcement,
            }),
            ["knowledge"] = Arr(b.KnowledgeList, k => new JsonArray(k.AttentionWinner, k.DecisionWinner, k.DecisionState)),
        };

        var m = c.Motor;
        var motor = new JsonObject
        {
            ["active_again"] = B(m.Active), ["attention"] = m.LastAttention, ["decision"] = m.Decision, ["involuntary_running"] = m.Involuntary,
            ["forced_attention"] = m.ForcedAttention, ["forced_decision"] = m.ForcedDecision,
            ["involuntary"] = Arr(Enumerable.Range(0, m.Latency.Length), i => new JsonObject { ["latency"] = (int)m.Latency[i], ["locus"] = m.Actions[i].Value }),
        };

        var g = c.Linguistic;
        var ling = new JsonObject
        {
            ["active"] = B(g.Active),
            ["vocab"] = Arr(g.Words, list => Arr(list, w => new JsonObject { ["word"] = w.Platonic, ["heard"] = w.Spoken, ["strength"] = w.Strength })),
            ["voice_loaded"] = B(g.VoiceLoaded),                         // the last word's byte (export: per word)
            ["countdown"] = g.Countdown, ["heard_verb"] = g.HeardVerb, ["heard_noun"] = g.HeardNoun,
            ["heard_verb_strength"] = g.HeardVerbStrength, ["heard_noun_strength"] = g.HeardNounStrength,
        };

        var r = c.Reproductive;
        var repro = new JsonObject
        {
            ["active"] = B(r.Active), ["is_fertile"] = B(r.Fertile), ["fertile"] = r.IAmFertile.Value, ["pregnant"] = r.IAmPregnant.Value,
            ["become_fertile"] = r.BecomeFertile.Value, ["receptive"] = r.ReceptiveToSperm.Value,
            ["mutation_chance"] = r.ChanceOfMutation.Value, ["mutation_degree"] = r.DegreeOfMutation.Value,
        };
        var ex = c.Expressive;
        var expressive = new JsonObject
        {
            ["active"] = B(ex.Active),
            ["expressions"] = Arr(Enumerable.Range(0, ex.Weights.Length), k => new JsonObject
            {
                ["weight"] = ex.Weights[k], ["drives"] = Fs(Enumerable.Range(0, ex.DriveWeights.GetLength(1)).Select(i => ex.DriveWeights[k, i])),
            }),
        };
        var l = c.Life;
        var life = new JsonObject
        {
            ["active"] = B(l.Active), ["asleep"] = l.Asleep.Value, ["death_trigger"] = l.Die.Value, ["ageing_triggers"] = Loci(l.Ageing),
            ["sex"] = l.Sex, ["life_stage"] = l.Stage, ["variant"] = l.Variant, ["age_ticks"] = l.Age, ["state"] = (int)l.State, ["born"] = B(l.Born),
        };

        var bio = c.ClassicBiochemistry;
        var biochem = new JsonObject
        {
            ["active"] = B(bio.Active),
            ["chemicals"] = Arr(Enumerable.Range(0, bio.Concentrations.Length), k => new JsonObject { ["decay"] = bio.DecayRates[k], ["concentration"] = bio.Concentrations[k] }),
            ["neuroemitter_count"] = bio.NeuroEmitters.Count,
            ["organs"] = Arr(bio.Organs, o => new JsonObject
            {
                ["clock_rate"] = o.ClockRate.Value, ["life_force"] = o.LifeForce.Value, ["repair_factor"] = o.RepairFactor.Value,
                ["injury"] = o.InjuryLocus.Value, ["biotick_start"] = o.Clock, ["initial_life_force"] = o.InitialLifeForce,
                ["short_term_life_force"] = o.ShortTermLifeForce, ["long_term_life_force"] = o.LongTermLifeForce,
                ["repair_rate"] = o.RepairRate, ["energy_cost"] = o.EnergyCost, ["atp_damage"] = o.AtpDamage,
                ["energy_ok"] = B(o.EnergyOk), ["receptor_count"] = o.ReceptorCount,
                ["reactions"] = Arr(o.Reactions, x => new JsonObject
                {
                    ["r1"] = new JsonArray(x.R1Amount, x.R1), ["r2"] = new JsonArray(x.R2Amount, x.R2),
                    ["p1"] = new JsonArray(x.P1Amount, x.P1), ["p2"] = new JsonArray(x.P2Amount, x.P2), ["rate"] = x.Rate.Value,
                }),
                ["receptor_groups"] = Arr(o.ReceptorGroups, grp => Arr(grp, y => new JsonObject
                {
                    ["organ"] = y.Organ, ["tissue"] = y.Tissue, ["locus"] = y.Locus, ["chemical"] = y.Chemical, ["threshold"] = y.Threshold,
                    ["nominal"] = y.Nominal, ["gain"] = y.Gain, ["flags"] = y.Flags, ["clock_rate_receptor"] = B(y.ClockRateReceptor),
                })),
                ["emitters"] = Arr(o.Emitters, y => new JsonObject
                {
                    ["organ"] = y.Organ, ["tissue"] = y.Tissue, ["locus"] = y.Locus, ["chemical"] = y.Chemical, ["threshold"] = y.Threshold,
                    ["rate"] = y.Rate, ["gain"] = y.Gain, ["flags"] = y.Flags,
                }),
            }),
        };

        return new JsonObject
        {
            ["skeletal"] = sk, ["own"] = own,
            ["faculties"] = new JsonObject
            {
                ["sensory"] = sensory, ["brain"] = brain, ["motor"] = motor, ["linguistic"] = ling, ["reproductive"] = repro,
                ["expressive"] = expressive, ["music"] = new JsonObject { ["active"] = B(c.Music.Active) }, ["life"] = life,
                ["biochemistry"] = biochem,
            },
        };
    }
}
