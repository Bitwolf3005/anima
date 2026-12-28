using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>Records with every key the archive writes, for what a loaded record doesn't have.</summary>
public static class BlankRecords
{
    // Records with every key the archive writes, for what a loaded record doesn't have (a new lobe, organ, ...) and
    // for building without a template. The values are placeholders: SaveBuildCreature writes each of them.

    /// <summary>For the checks (<c>--blank</c>): build a loaded creature's faculties from nothing.</summary>
    public static bool BlankFacultiesCheck;

    internal static Rec Blank(string? cls, string keys)
    {
        var r = new Rec();
        if (cls != null) r["_class"] = cls;
        foreach (var k in keys.Split(' ')) r[k] = 0;
        return r;
    }

    internal static List<object?> Several(int n, Func<object?> item) => Enumerable.Range(0, n).Select(_ => item()).ToList();

    /// <summary>The nine faculties, in the order Creature::OwnRead has them.</summary>
    internal static List<object?> BlankFaculties()
    {
        var sensory = Blank("SensoryFaculty", "active added_friend_or_foe");
        sensory["category_agents"] = Several(40, () => null);
        sensory["stimuli"] = Several(99, () =>
        {
            var s = Blank(null, "gene type event from_ to noun_strength verb_strength noun verb sentence features multiplier no_learning");
            s["chemicals"] = Several(4, () => null);
            return s;
        });
        foreach (var k in "friends friend_monikers friend_last_seen algorithms".Split(' ')) sensory[k] = new List<object?>();

        var brain = Blank("Brain", "processing_instincts knowledge_drive active_again");
        brain["active"] = null;      // set from active_again, as for a loaded one that lacks it
        foreach (var k in "lobes tracts components instincts knowledge".Split(' ')) brain[k] = new List<object?>();

        var motor = Blank("MotorFaculty", "attention decision involuntary_running forced_attention forced_decision active_again");
        motor["active"] = null;
        motor["involuntary"] = Several(8, () => Blank(null, "latency locus"));

        var linguistic = Blank("LinguisticFaculty", "active countdown heard_verb heard_noun heard_verb_strength heard_noun_strength");
        linguistic["vocab"] = Several(7, () => new List<object?>());

        var expressive = Blank("ExpressiveFaculty", "active");
        expressive["expressions"] = Several(6, () =>
        {
            var e = Blank(null, "weight");
            e["drives"] = Several(20, () => null);
            return e;
        });

        var biochemistry = Blank("Biochemistry", "active neuroemitter_count");
        biochemistry["chemicals"] = Several(256, () => Blank(null, "decay concentration"));
        biochemistry["neuroemitters"] = Several(128, () =>
        {
            var n = Blank(null, "sample_rate accumulator");
            n["sample_rate"] = 0f; n["accumulator"] = 0f;
            n["input_refs"] = Several(3, () => new FloatPtr(null, "", -1, -1));
            n["outputs"] = Several(4, () => new List<object?> { 0, 0f });
            return n;
        });
        biochemistry["organs"] = new List<object?>();

        return new Rec[]
        {
            sensory, brain, motor, linguistic,
            Blank("ReproductiveFaculty", "active is_fertile fertile pregnant become_fertile receptive mutation_chance mutation_degree"),
            expressive,
            Blank("MusicFaculty", "active"),
            Blank("LifeFaculty", "active asleep death_trigger ageing_triggers sex life_stage variant age_ticks state born"),
            biochemistry,
        }.Select(r => (object?)new Ref(r, true)).ToList();
    }

    internal const string ComponentKeys = "id update_time is_tract run_init_always initialised init_rule update_rule";

    internal static Rec BlankLobe() => Blank("Lobe", ComponentKeys + " winner token tissue neurons x y width height colour name inputs");

    internal static Rec BlankTract()
    {
        var t = Blank("Tract", ComponentKeys + " name src src_min src_max src_dendrites src_var dst dst_min dst_max dst_dendrites dst_var dendrites weak_ids migrates random");
        t["reinforcement"] = Several(2, () => Blank(null, "enabled threshold rate chemical"));
        return t;
    }

    internal static Rec BlankNeuron() => Blank(null, "id states");

    internal static Rec BlankOrgan()
    {
        var o = Blank("Organ", "clock_rate life_force repair_factor injury biotick_start initial_life_force short_term_life_force long_term_life_force repair_rate energy_cost atp_damage energy_ok receptor_count biochemistry");
        foreach (var k in "reactions receptor_groups emitters".Split(' ')) o[k] = new List<object?>();
        return o;
    }

    internal static Rec BlankReaction() => Blank(null, "r1 r2 rate p1 p2");

    internal static Rec BlankReceptor() => Blank("Receptor", "organ tissue locus chemical threshold nominal gain flags locus_ref clock_rate_receptor");

    internal static Rec BlankEmitter() => Blank(null, "organ tissue locus chemical threshold rate gain flags locus_ref");

    /// <summary>The first n records of <c>e[key]</c> (a list the archive holds itself), blank ones added past its end.</summary>
    internal static List<Rec> Grow(Rec e, string key, int n, Func<Rec> blank)
    {
        var was = (List<object?>)e[key]!;
        var l = Enumerable.Range(0, n).Select(i => i < was.Count ? (Rec)was[i]! : blank()).ToList();
        e[key] = l.Cast<object?>().ToList();
        return l;
    }

    /// <summary>The same for a list of objects.</summary>
    internal static List<Rec> GrowObjects(List<object?> was, int n, Func<Rec> blank, out List<object?> refs)
    {
        var l = Enumerable.Range(0, n).Select(i => i < was.Count ? (Ref)was[i]! : new Ref(blank(), true)).ToList();
        refs = l.Cast<object?>().ToList();
        return l.Select(r => r.Target!).ToList();
    }
}
