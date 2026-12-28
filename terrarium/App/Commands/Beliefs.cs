using System.Globalization;
using System.Text;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

/// <summary>`beliefs`: reads what a norn has learned. A world runs headless, and the norn's drive→concept dendrites
/// are turned into sentences ("when hungry for carbohydrate: eat fruit, good"). The brain is only read, never changed.
///
/// Where learning lives (norn.bondi.48 genome, tract 0.2.7 "Drive -> Combination"): the combination lobe has
/// 440 concept neurons, neuron k meaning "verb k/40 applied to noun k%40". Twenty drives reach them through 80
/// migrating dendrites. Weight 0 is short-term and is pushed by reward (chem 204) and punishment (chem 205) while
/// the concept is susceptible. Weight 1 is long-term and relaxes toward weight 0. Weak dendrites (|w1|, var 7) move
/// to new concepts, so a norn holds at most 80 beliefs at once.</summary>
sealed class BeliefsCommand() : WorldCommand("beliefs", "run a world and read a norn's learned beliefs from its brain")
{
    sealed class Lexicon
    {
        public string[] Drives = new string[20], Nouns = new string[40], Actions = Array.Empty<string>();
        public Lexicon(string catalogueDir)
        {
            var a = CatalogueFile.Load(catalogueDir);
            List<string> Get(string n) => a.TryGetValue(n, out var l) ? l : new List<string>();
            var d = Get("Creature Drives"); var c = Get("Agent Categories");
            for (int i = 0; i < 20; i++) Drives[i] = i < d.Count ? d[i] : $"drive {i}";
            for (int i = 0; i < 40; i++) Nouns[i] = i < c.Count ? c[i] : $"category {i}";
            Actions = Get("Creature Actions").ToArray();
        }
        public string Verb(int n)
        {
            var map = MotorFaculty.ScriptMappings;
            int off = n >= 0 && n < map.Length ? map[n] : -1;
            return off >= 0 && off < Actions.Length ? Actions[off] : $"verb {n}";
        }
        public string Concept(int k) => $"{Verb(k / 40)} {Nouns[k % 40]}";
    }

    /// <summary>What is known about one belief (drive, concept) over the life: how its short-term weight was pushed,
    /// split by awake and dreaming, and whether the norn was doing that very thing when it was pushed.</summary>
    sealed class BeliefHistory
    {
        public float DreamUp, DreamDown, AwakeUp, AwakeDown;
        public int AwakeMatching, AwakeOther;
        public float MatchAmt, RelatedAmt, ForeignAmt;  // awake push size: doing this concept / sharing its verb or noun / neither
        public bool Superstition => AwakeUp + AwakeDown > 0.3f && ForeignAmt > 0.6f * (MatchAmt + RelatedAmt + ForeignAmt);
        public bool DreamOnly => DreamUp + DreamDown > 0 && AwakeUp + AwakeDown < 0.02f;          // awake pushes while the decision/attention winners were this concept, or not
        public uint FirstSeen, LastPushed;
        public float PeakLt;
        public readonly Dictionary<string, float> OtherActs = new();   // awake pushes, by what the norn was doing instead
    }

    public override int Run(string[] args)
    {
        var builder = new WorldBuilder(Setup);
        int ticks = 72000, every = 12000, which = 0;
        bool structure = false;
        float show = 0.05f;
        string? logPath = null, jsonPath = null, profile = null;
        bool fear = false;
        string? track = null, pat = null;
        int patFrom = 0, patAny = 0;
        var o = Options()
            .Int("--ticks", "ticks to run (default 72000)", v => ticks = v)
            .Int("--every", "ticks between belief readings (default 12000)", v => every = v)
            .Int("--norn", "which starting creature (default 0)", v => which = v)
            .Value("--min", "W", "show beliefs with |long-term weight| at least W (default 0.05)", v => show = float.Parse(v, CultureInfo.InvariantCulture))
            .Value("--log", "FILE", "every belief change (formed, flipped, forgotten), one per line", v => logPath = v)
            .Value("--json", "FILE", "the final beliefs and their histories", v => jsonPath = v)
            .Value("--profile", "DRIVE", "at the end, what the norn did while DRIVE was high", v => profile = v)
            .Value("--track", "DRIVE/CONCEPT", "print this belief at every reading, e.g. \"scared/eat food\"", v => track = v)
            .Value("--pat", "DRIVE/CONCEPT", "be a keeper: pat (DS's pointer pat, stim 1) when the norn does CONCEPT while DRIVE >= 0.3, "
                   + "at most every 50 ticks; DRIVE \"any\" pats whatever it feels", v => pat = v)
            .Int("--pat-from", "tick the patting starts (default 0)", v => patFrom = v)
            .Flag("--fear", "at the end, what made fear and anger rise", () => fear = true)
            .Flag("--quiet", "summary lines only, beliefs at the end", () => Quiet = true)
            .Flag("--structure", "print the brain's lobes and tracts and stop", () => structure = true);
        if (o.Parse(args) is int code) return code;

        var lex = new Lexicon(InstallDirs.For(InstallDir)[InstallDirs.Catalogue]);
        (int Drive, int Concept) Parse(string v)
        {
            var parts = v.Split('/');
            int dr = parts[0] == "any" ? -1 : Array.IndexOf(lex.Drives, parts[0]);
            int cc = Enumerable.Range(0, 440).First(k => lex.Concept(k) == parts[1]);
            return (dr, cc);
        }
        var tr = track != null ? Parse(track) : (-2, -1);
        var pt = pat != null ? Parse(pat) : (-2, -1);
        uint lastPat = 0;
        int pats = 0;
        var w = builder.NewWorld();
        var c = w.Creatures.Values.ElementAt(which);
        var b = c.ClassicBrain;
        if (structure) { PrintStructure(b); return 0; }

        var tract = b.Tracts.First(t => t.SrcLobe.Name == "driv" && t.DstLobe.Name == "comb");
        var decn = b.GetLobe("decn")!; var attn = b.GetLobe("attn")!;
        var hist = new Dictionary<(int, int), BeliefHistory>();
        var ring = new (int Concept, float[] Drives)[Lag];
        long seen = 0;
        var prev = tract.Dendrites.Select(d => (d.Src.Id, d.Dst.Id, d.Weights[0], d.Weights[1])).ToArray();
        var log = logPath != null ? new StreamWriter(logPath) : null;
        int lastState = -1;
        var states = new Dictionary<LifeState, int>();
        Console.WriteLine($"norn {C2EWorld.NameOf(c)}  {tract.Dendrites.Count} belief slots");
        // --fear: what made fear (chem 158) and anger (160, which turns into fear) rise, tick by tick
        var events = new List<(int Gene, long From, int Event)>();
        if (fear) c.Sensory.Observer = (g, f, e) => events.Add((g, f, e));
        var rise = new Dictionary<string, (double Fear, double Anger, int N)>();
        var riseDoing = new Dictionary<string, double>();
        double fear0 = c.GetChemical(158), anger0 = c.GetChemical(160);
        string Sender(long id) => w.Get(id) is Agent a ? $"{a.Family} {a.Genus} {a.Species}" + (a.Kind == Kind.Creature ? " creature" : "") : id == 0 ? "nobody" : "gone";

        while (w.Tick < ticks && c.Life.State != LifeState.Dead)
        {
            w.RunTick();
            var st = c.Life.State;
            states[st] = states.GetValueOrDefault(st) + 1;
            if ((int)st != lastState) { log?.WriteLine($"{w.Tick} state {st}"); lastState = (int)st; }
            bool dreaming = b.ProcessingInstincts;
            int doing = decn.Winner * 40 + attn.Winner;
            // reality: what the drives did over the Lag ticks after the norn was doing a concept (awake only)
            var now = new float[20];
            for (int k = 0; k < 20; k++) now[k] = (float)c.GetDriveLevel(k);
            if (st == LifeState.Alive)
            {
                var past = ring[seen % Lag];
                if (seen >= Lag && past.Drives != null && past.Concept < 440)
                {
                    RealTicks[past.Concept]++;
                    double rp = c.GetChemical(204) - c.GetChemical(205);
                    RealRp[past.Concept] += rp; BaseRp += rp;
                    for (int k = 0; k < 20; k++)
                        if (past.Drives[k] >= CondLevel)
                        {
                            CondTicks[past.Concept, k]++; CondRp[past.Concept, k] += rp;
                            BaseCondTicks[k]++; BaseCondRp[k] += rp;
                        }
                    for (int k = 0; k < 20; k++) { float dd = now[k] - past.Drives[k]; RealDelta[past.Concept, k] += dd; BaseDelta[k] += dd; }
                    BaseTicks++;
                }
                ring[seen % Lag] = (doing, now);
                seen++;
            }
            else seen = 0;
            for (int i = 0; i < tract.Dendrites.Count; i++)
            {
                var d = tract.Dendrites[i];
                var p = prev[i];
                float w0 = d.Weights[0], w1 = d.Weights[1];
                if (d.Src.Id != p.Item1 || d.Dst.Id != p.Item2)
                {
                    log?.WriteLine($"{w.Tick} forget  {Sentence(lex, p.Item1, p.Item2, p.Item4)}  -> slot now {lex.Drives[d.Src.Id]} / {lex.Concept(d.Dst.Id)} st {w0:0.00}");
                    if (Math.Abs(p.Item4) >= 0.05f) Forgotten++;
                    p = (d.Src.Id, d.Dst.Id, 0f, 0f);                     // a new belief: its first weight is a push from zero
                }
                float dw = w0 - p.Item3;
                if (Math.Abs(dw) > 1e-5f && Math.Abs(w0) > Math.Abs(p.Item3) - 1e-6f)   // a push, not the relaxation back
                {
                    var key = (d.Src.Id, d.Dst.Id);
                    if (!hist.TryGetValue(key, out var h)) hist[key] = h = new BeliefHistory { FirstSeen = w.Tick };
                    h.LastPushed = w.Tick;
                    if (dreaming) { if (dw > 0) h.DreamUp += dw; else h.DreamDown -= dw; }
                    else
                    {
                        if (dw > 0) h.AwakeUp += dw; else h.AwakeDown -= dw;
                        if (doing == d.Dst.Id) { h.AwakeMatching++; h.MatchAmt += Math.Abs(dw); }
                        else
                        {
                            if (doing / 40 == d.Dst.Id / 40 || doing % 40 == d.Dst.Id % 40) h.RelatedAmt += Math.Abs(dw); else h.ForeignAmt += Math.Abs(dw);
                            h.AwakeOther++;
                            string what = lex.Concept(doing);
                            h.OtherActs[what] = h.OtherActs.GetValueOrDefault(what) + Math.Abs(dw);
                        }
                    }
                    if (log != null && Math.Sign(w0) != Math.Sign(p.Item3) && Math.Abs(w0) > 0.02f)
                        log.WriteLine($"{w.Tick} {(dreaming ? "dream " : "awake ")} {Sentence(lex, d.Src.Id, d.Dst.Id, w0)}  (st {w0:0.00}{(dreaming ? "" : $", doing {lex.Concept(doing)}")})");
                }
                if (hist.TryGetValue((d.Src.Id, d.Dst.Id), out var hh) && Math.Abs(w1) > Math.Abs(hh.PeakLt)) hh.PeakLt = w1;
                prev[i] = (d.Src.Id, d.Dst.Id, w0, w1);
            }
            if (fear)
            {
                double f1 = c.GetChemical(158), a1 = c.GetChemical(160);
                double df = f1 - fear0, da = a1 - anger0;
                fear0 = f1; anger0 = a1;
                if (df > 0.002 || da > 0.002)
                {
                    string cause = events.Count == 0 ? "no stimulus"
                        : string.Join(" + ", events.Select(e => e.Gene <= -100 ? $"DRIV {-100 - e.Gene} from {Sender(e.From)} ev {e.Event}"
                                                              : $"stim {e.Gene} from {Sender(e.From)}").Distinct().OrderBy(x => x));
                    var r = rise.GetValueOrDefault(cause);
                    rise[cause] = (r.Fear + Math.Max(0, df), r.Anger + Math.Max(0, da), r.N + 1);
                    if (df > 0.01 && doing < 440) riseDoing[lex.Concept(doing)] = riseDoing.GetValueOrDefault(lex.Concept(doing)) + df;
                }
                events.Clear();
            }
            if (pt.Item2 >= 0 && w.Tick >= patFrom && st == LifeState.Alive && doing == pt.Item2 && w.Tick - lastPat >= 50
                && (pt.Item1 < 0 || c.GetDriveLevel(pt.Item1) >= CondLevel))
            {
                c.Stimulate(1, 1f, C2EWorld.HandId);
                lastPat = w.Tick;
                pats++;
            }
            if (tr.Item2 >= 0 && w.Tick % every == 0)
            {
                var slot = tract.Dendrites.FirstOrDefault(d => d.Src.Id == tr.Item1 && d.Dst.Id == tr.Item2);
                Console.WriteLine($"track t {w.Tick,7}  {track}: {(slot == null ? "no slot" : $"st {slot.Weights[0]:+0.00;-0.00} lt {slot.Weights[1]:+0.00;-0.00}")}  pats {pats}"
                    + $"  felt-when {FeltWhen(tr.Item1, tr.Item2):+0.0;-0.0} ({CondTicks[tr.Item2, tr.Item1]}t)");
            }
            if (w.Tick % every == 0) Print(w.Tick, c, tract, lex, hist, show);
        }
        log?.Dispose();
        Quiet = false;
        Console.WriteLine($"end tick {w.Tick}, {c.Life.State}; time in states: {string.Join(" ", states.Select(s => $"{s.Key} {s.Value}"))}");
        Print(w.Tick, c, tract, lex, hist, show);
        if (fear)
        {
            Console.WriteLine("fear/anger rises by cause (fear, anger, ticks):");
            foreach (var kv in rise.OrderByDescending(kv => kv.Value.Fear + kv.Value.Anger).Take(15))
                Console.WriteLine($"  {kv.Value.Fear,7:0.00} {kv.Value.Anger,7:0.00} {kv.Value.N,6}  {kv.Key}");
            Console.WriteLine("doing at fear jumps > 0.01: " + string.Join(", ", riseDoing.OrderByDescending(x => x.Value).Take(10).Select(x => $"{x.Key} {x.Value:0.00}")));
        }
        if (profile != null)
        {
            int k = Array.IndexOf(lex.Drives, profile);
            Console.WriteLine($"while {profile} >= {CondLevel} ({BaseCondTicks[k]} awake ticks, {100.0 * BaseCondTicks[k] / Math.Max(1, BaseTicks):0.0}%), the norn was doing:");
            foreach (int cc in Enumerable.Range(0, 440).OrderByDescending(cc => CondTicks[cc, k]).Take(12))
                Console.WriteLine($"  {lex.Concept(cc),-22} {CondTicks[cc, k],6}t  felt {FeltWhen(k, cc):+0.0;-0.0}");
            Console.WriteLine("drive high-time: " + string.Join(", ", Enumerable.Range(0, 20).Where(i => BaseCondTicks[i] > 0)
                .OrderByDescending(i => BaseCondTicks[i]).Select(i => $"{lex.Drives[i]} {100.0 * BaseCondTicks[i] / Math.Max(1, BaseTicks):0.0}%")));
        }
        if (jsonPath != null) WriteJson(jsonPath, w.Tick, tract, lex, hist);
        return 0;
    }

    static bool Quiet;
    const int Lag = 20;
    static readonly long[] RealTicks = new long[440];
    static readonly double[,] RealDelta = new double[440, 20];
    static readonly double[] BaseDelta = new double[20];
    static long BaseTicks;
    static readonly double[] RealRp = new double[440];
    static double BaseRp;
    const float CondLevel = 0.3f;
    static readonly long[,] CondTicks = new long[440, 20];
    static readonly double[,] CondRp = new double[440, 20];
    static readonly long[] BaseCondTicks = new long[20];
    static readonly double[] BaseCondRp = new double[20];

    /// <summary>As <see cref="Felt"/>, but only over acts done while the drive was at least CondLevel, against the
    /// average while it was: does the act help in the very situation the belief is about?</summary>
    static double? FeltWhen(int drive, int concept) =>
        CondTicks[concept, drive] < 40 ? null
            : (CondRp[concept, drive] / CondTicks[concept, drive] - BaseCondRp[drive] / Math.Max(1, BaseCondTicks[drive])) * 100;

    static string Judge(float lt, double? f) => f is not double v ? "untested" : Math.Abs(v) < 0.3 ? "neutral" : (lt > 0) == (v > 0) ? "true" : "false";

    /// <summary>Reward minus punishment (chems 204, 205) Lag ticks after doing the concept, against the average.</summary>
    static double? Felt(int concept) =>
        RealTicks[concept] < 40 ? null : (RealRp[concept] / RealTicks[concept] - BaseRp / Math.Max(1, BaseTicks)) * 100;

    /// <summary>Whether the act really felt good or bad, by reward minus punishment after it.</summary>
    static string FeltVerdict(float lt, int concept)
    {
        if (Felt(concept) is not double f) return "untested";
        if (Math.Abs(f) < 0.3) return "neutral";
        return (lt > 0) == (f > 0) ? "true" : "false";
    }

    /// <summary>What doing the concept did to the drive, against the average: negative means the drive fell more than
    /// usual over the following Lag ticks. Null if the norn did it for fewer than 40 awake ticks.</summary>
    static double? Effect(int drive, int concept) =>
        RealTicks[concept] < 40 ? null : (RealDelta[concept, drive] / RealTicks[concept] - BaseDelta[drive] / Math.Max(1, BaseTicks)) / Lag * 1000;

    /// <summary>"true", "false" or "untested": a good belief is true if the drive falls, a bad one if it rises.</summary>
    static string Verdict(float lt, int drive, int concept)
    {
        if (Effect(drive, concept) is not double e) return "untested";
        if (Math.Abs(e) < 0.05) return "no effect";
        return (lt > 0) == (e < 0) ? "true" : "false";
    }
    static int Forgotten;

    static string Sentence(Lexicon lex, int drive, int concept, float lt)
    {
        string verdict = lt > 0 ? "good" : "bad";
        string strength = Math.Abs(lt) switch { > 0.5f => "sure", > 0.2f => "fairly sure", > 0.05f => "a hunch", _ => "faint" };
        return $"when {lex.Drives[drive]}: {lex.Concept(concept)} is {verdict} ({strength}, {lt:+0.00;-0.00})";
    }

    static void Print(uint tick, Creature c, Tract tract, Lexicon lex, Dictionary<(int, int), BeliefHistory> hist, float show)
    {
        var rows = tract.Dendrites.Where(d => Math.Abs(d.Weights[1]) >= show).OrderByDescending(d => Math.Abs(d.Weights[1])).ToList();
        int dream = 0, sup = 0, innate = 0;
        var verdicts = rows.GroupBy(d => Judge(d.Weights[1], FeltWhen(d.Src.Id, d.Dst.Id))).ToDictionary(g => g.Key, g => g.Count());
        foreach (var d in rows)
        {
            if (!hist.TryGetValue((d.Src.Id, d.Dst.Id), out var h)) { innate++; continue; }
            if (h.DreamOnly) dream++;
            if (h.Superstition) sup++;
        }
        Console.WriteLine($"-- tick {tick}  stage {c.Life.Stage} {c.Life.State}  {rows.Count} beliefs >= {show}: dream-only {dream}, superstitions {sup}, never pushed {innate}; forgotten so far {Forgotten}; in context: {string.Join(", ", verdicts.OrderBy(v => v.Key).Select(v => $"{v.Key} {v.Value}"))}");
        foreach (var d in rows)
        {
            string src = "";
            if (hist.TryGetValue((d.Src.Id, d.Dst.Id), out var h))
            {
                float dr = h.DreamUp + h.DreamDown, awake = h.AwakeUp + h.AwakeDown;
                src = (h.Superstition ? "  SUPERSTITION" : h.DreamOnly ? "  DREAMT" : "") + $"  [dream {dr:0.00}, awake {awake:0.00}; awake while doing it {h.AwakeMatching}, doing other {h.AwakeOther}]";
            }
            string real = Effect(d.Src.Id, d.Dst.Id) is double e
                ? $"  | in context {Judge(d.Weights[1], FeltWhen(d.Src.Id, d.Dst.Id))} ({FeltWhen(d.Src.Id, d.Dst.Id):+0.0;-0.0}, {CondTicks[d.Dst.Id, d.Src.Id]}t) | felt {FeltVerdict(d.Weights[1], d.Dst.Id)} ({Felt(d.Dst.Id):+0.0;-0.0}) | drive {Verdict(d.Weights[1], d.Src.Id, d.Dst.Id)} ({e:+0.00;-0.00}) | {RealTicks[d.Dst.Id]}t"
                : "  | untested";
            if (!Quiet) Console.WriteLine("  " + Sentence(lex, d.Src.Id, d.Dst.Id, d.Weights[1]) + real + src);
        }
    }

    static void WriteJson(string path, uint tick, Tract tract, Lexicon lex, Dictionary<(int, int), BeliefHistory> hist)
    {
        var sb = new StringBuilder();
        sb.Append($"{{\"tick\":{tick},\"slots\":[");
        sb.Append(string.Join(",", tract.Dendrites.Select(d => string.Create(CultureInfo.InvariantCulture,
            $"{{\"drive\":{d.Src.Id},\"concept\":{d.Dst.Id},\"st\":{d.Weights[0]},\"lt\":{d.Weights[1]}}}"))));
        sb.Append("],\"history\":[");
        sb.Append(string.Join(",", hist.Select(kv => string.Create(CultureInfo.InvariantCulture,
            $"{{\"drive\":{kv.Key.Item1},\"concept\":{kv.Key.Item2},\"text\":\"{lex.Drives[kv.Key.Item1]} / {lex.Concept(kv.Key.Item2)}\","
            + $"\"dreamUp\":{kv.Value.DreamUp},\"dreamDown\":{kv.Value.DreamDown},\"awakeUp\":{kv.Value.AwakeUp},\"awakeDown\":{kv.Value.AwakeDown},"
            + $"\"match\":{kv.Value.AwakeMatching},\"other\":{kv.Value.AwakeOther},\"first\":{kv.Value.FirstSeen},\"last\":{kv.Value.LastPushed},\"peakLt\":{kv.Value.PeakLt},\"matchAmt\":{kv.Value.MatchAmt},\"relAmt\":{kv.Value.RelatedAmt},\"forAmt\":{kv.Value.ForeignAmt},"
            + $"\"otherActs\":{{{string.Join(",", kv.Value.OtherActs.OrderByDescending(x => x.Value).Take(4).Select(x => $"\"{x.Key}\":{x.Value}"))}}}}}"))));
        sb.Append("]}");
        File.WriteAllText(path, sb.ToString());
    }

    static void PrintStructure(Brain b)
    {
        foreach (var l in b.Lobes)
            Console.WriteLine($"lobe {l.Name,-5} {l.Neurons.Count,4} neurons  update {l.UpdateTime}");
        foreach (var t in b.Tracts)
            Console.WriteLine($"tract {t.Name,-10} {t.SrcLobe.Name}[{t.SrcMin}-{t.SrcMax}] -> {t.DstLobe.Name}[{t.DstMin}-{t.DstMax}]  "
                + $"{t.Dendrites.Count} dendrites  migrates {t.Migrates}  srcVar {t.SrcVar} dstVar {t.DstVar}");
        Console.WriteLine($"instincts {b.Instincts.Count}");
    }
}
