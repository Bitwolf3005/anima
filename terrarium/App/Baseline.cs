// A population baseline run: one run from a C2E save, written in the same files a recorded run of DS itself
// produces, so the same analysis reads both engines:
//   history.json  every moniker's history as `hist` reports it (events [type, mon1, mon2, tage, wnam, wtik])
//   deaths.txt    the watcher's journal: one line per creature on its first dead tick (moniker wtik tage stage 255 chems)
//   run.json      run, seed, world, target, crash, eggs, start_tick, tick, wall_s, creatures, deaths, max_generation, peak_mb,
//                 script_errors ([f, g, s, event, message, count] per run error kind)
//                 deferred_ops ([f, g, s, event, op, count] per op run as a no-op)
// A throw from the world's tick is our "crash": it is logged as the run's outcome and the run ends there.
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

public static class Baseline
{
    public static int Run(C2EWorld w, int run, uint seed, int ticks, int every, string outDir, int profileEvery = 0, int tickrecEvery = 0, int tickrecEco = 0)
    {
        Directory.CreateDirectory(outDir);
        string world = $"terrarium-{run:00}";
        string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        long peak = 0;
        uint start = w.Tick, end = start + (uint)ticks;
        int eggs = w.EggCount;
        string? crash = null;
        var dead = new HashSet<string>();
        var journal = new StringBuilder();

        // genomes/<moniker>.gen, each creature's genome as first seen (start norns and every newborn)
        var genomeDir = Directory.CreateDirectory(Path.Combine(outDir, "genomes")).FullName;
        var dumped = new HashSet<string>();

        // organs.txt, one line per organ death: wtik moniker organ-index age initial-life-force alive-organs-left
        var organLog = new StreamWriter(Path.Combine(outDir, "organs.txt"));
        var deadOrgans = new HashSet<(string, int)>();

        // Probe: ANIMA_PROBE="moniker-prefix:every[:from]" writes probe.txt, one line per sample for each living
        // matching creature: wtik moniker age stage, 256 chemicals (R), then each organ's LifeForce locus and long-term
        // life force over initial (R), so two runs can be diffed for the first value that differs
        var probeSpec = Environment.GetEnvironmentVariable("ANIMA_PROBE")?.Split(':');
        var probe = probeSpec != null ? new StreamWriter(Path.Combine(outDir, "probe.txt")) : null;
        int probeEvery = probeSpec != null ? int.Parse(probeSpec[1]) : 0;
        long probeFrom = probeSpec is { Length: > 2 } ? long.Parse(probeSpec[2]) : 0;
        var heard = probeSpec != null ? new StreamWriter(Path.Combine(outDir, "heard.txt")) : null;
        var saidSeen = new Dictionary<long, uint>();   // speaker -> tick of the last sentence logged
        var pending = new List<(uint T, long L, long S, string Head, StringBuilder Snap)>();

        void Journal()
        {
            foreach (var c in w.Creatures.Values)
            {
                if (probe != null && w.Tick >= probeFrom && w.Tick % probeEvery == 0 && c.Life.State != LifeState.Dead
                    && c.State.Moniker.StartsWith(probeSpec![0]) && c.HasClassicBiochemistry)
                {
                    var sb = new StringBuilder(F($"{w.Tick} {c.State.Moniker} {c.Life.Age} {c.Life.Stage}"));
                    for (int i = 0; i < 256; i++) sb.Append(' ').Append(c.GetChemical(i).ToString("R", CultureInfo.InvariantCulture));
                    foreach (var o in c.ClassicBiochemistry.Organs)
                        sb.Append(" o").Append(o.LifeForce.Value.ToString("R", CultureInfo.InvariantCulture))
                          .Append('/').Append((o.LongTermLifeForce / o.InitialLifeForce).ToString("R", CultureInfo.InvariantCulture));
                    // opinions: forf state 0 (mean, min, max, count < 0), then sex drive (13)
                    if (c.Brain is Anima.C2E.Life.Brain.Brain cb && cb.GetLobe("forf") is { } forf)
                    {
                        var op = forf.Neurons.Select(n => n.States[0]).ToArray();
                        sb.Append(F($" forf {op.Average():0.0000} {op.Min():0.0000} {op.Max():0.0000} {op.Count(x => x < 0)}"));
                    }
                    sb.Append(F($" sex {c.GetDriveLevel(13):0.000} attn {c.Motor.LastAttention} decn {c.Motor.Decision}"));
                    if (w.Get(c.State.Self) is Agent me)
                    {
                        // nearest creature (distance, my opinion of it), creatures within 300 px (count, mean
                        // opinion), nearest food (category 11) or fruit (8), all in the same metaroom
                        var (nnD, nnL, nearN, nearL) = (-1.0, 0f, 0, 0f); int touchN = 0, rngN = 0; double rng = w.RangeOf(me);
                        foreach (var o in w.Creatures.Values)
                        {
                            if (o == c || o.Life.State == LifeState.Dead || w.Get(o.State.Self) is not Agent oa || !SameMeta(me, oa)) continue;
                            double d = Dist(me, oa);
                            c.GetOpinionOfCreature(o.State.Self, out float like, out _);
                            if (nnD < 0 || d < nnD) (nnD, nnL) = (d, like);
                            if (d < 300) { nearN++; nearL += like; }
                            if (w.Senses.CanTouch(me, oa)) touchN++;
                            if (d <= rng) rngN++;
                        }
                        int foodN = 0, foodR = 0;
                        foreach (var a in w.Agents)
                            if (!a.Garbage && (a.Category == 11 || a.Category == 8) && SameMeta(me, a)) { foodN++; if (Dist(me, a) <= rng) foodR++; }
                        sb.Append(F($" pos {me.CentreX:0} {me.CentreY:0} nn {nnD:0} {nnL:0.000} near {nearN} {(nearN > 0 ? nearL / nearN : 0):0.000} food {NearestFood(me):0} touch {touchN} rng {rng:0} {rngN} foodn {foodN} {foodR}"));
                    }
                    probe.WriteLine(sb);
                }
                // heard.txt: each sentence a probed creature says, per living creature that hears it: say tick,
                // listener, speaker, listener's opinion of the speaker, listener hunger drives 1-3 (sum), then at +0/+200/+1000
                // ticks: decn attn distance-to-speaker distance-to-food; the line is written at +1000
                if (heard != null && c.Life.State != LifeState.Dead && c.State.Moniker.StartsWith(probeSpec![0])
                    && w.LastSaid.TryGetValue(c.State.Self, out var said) && (!saidSeen.TryGetValue(c.State.Self, out var ss) || ss != said.Tick)
                    && (saidSeen[c.State.Self] = said.Tick) >= 0 && w.Get(c.State.Self) is Agent spk)
                    foreach (var o in w.Creatures.Values)
                    {
                        if (o == c || o.Life.State == LifeState.Dead || !o.HasClassicBiochemistry || w.Get(o.State.Self) is not Agent la
                            || !w.Senses.CanHear(la, spk)) continue;
                        o.GetOpinionOfCreature(c.State.Self, out float like, out _);
                        double hunger = o.GetDriveLevel(1) + o.GetDriveLevel(2) + o.GetDriveLevel(3);
                        pending.Add((w.Tick, o.State.Self, c.State.Self, F($"{w.Tick} {o.State.Moniker} {c.State.Moniker} {like:0.000} {hunger:0.000} \"{said.Text}\""), new StringBuilder()));
                    }
                if (c.HasClassicBiochemistry && c.Life.State != LifeState.Dead)
                {
                    var os = c.ClassicBiochemistry.Organs;
                    for (int k = 0; k < os.Count; k++)
                        if (!os[k].IsAlive && deadOrgans.Add((c.State.Moniker, k)))
                            organLog.WriteLine(F($"{w.Tick} {c.State.Moniker} {k} {c.Life.Age} {os[k].InitialLifeForce:0} {os.Count(o => o.IsAlive)}"));
                }
                if (dumped.Add(c.State.Moniker))
                    File.WriteAllBytes(Path.Combine(genomeDir, c.State.Moniker + ".gen"), c.GenomeData);
                if (c.Life.State != LifeState.Dead || !dead.Add(c.State.Moniker)) continue;
                journal.Append(F($"{c.State.Moniker} {w.Tick} {c.Life.Age} {c.Life.Stage}"));
                for (int i = 1; i <= 255; i++) journal.Append(' ').Append(c.GetChemical(i).ToString("0.000000", CultureInfo.InvariantCulture));
                journal.Append('\n');
            }
        }
        void HeardTick()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i]; long dt = w.Tick - p.T;
                if (dt != 0 && dt != 200 && dt != 1000) continue;
                if (!w.Creatures.TryGetValue(p.L, out var lc) || lc.Life.State == LifeState.Dead || w.Get(p.L) is not Agent la) { pending.RemoveAt(i); continue; }
                double ds = w.Get(p.S) is Agent sa ? Dist(la, sa) : -1;
                p.Snap.Append(F($" | {lc.Motor.Decision} {lc.Motor.LastAttention} {ds:0} {NearestFood(la):0}"));
                if (dt == 1000) { heard!.WriteLine(p.Head + p.Snap); pending.RemoveAt(i); }
            }
        }
        static double Dist(Agent a, Agent b) { double dx = a.CentreX - b.CentreX, dy = a.CentreY - b.CentreY; return Math.Sqrt(dx * dx + dy * dy); }
        bool SameMeta(Agent a, Agent b) => (w.Map.RoomOf(a)?.Metaroom ?? -1) == (w.Map.RoomOf(b)?.Metaroom ?? -2);
        double NearestFood(Agent me)
        {
            double best = -1;
            foreach (var a in w.Agents)
                if (!a.Garbage && (a.Category == 11 || a.Category == 8) && SameMeta(me, a))
                { double d = Dist(me, a); if (best < 0 || d < best) best = d; }
            return best;
        }

        // profile.txt, every profileEvery ticks one line per born, living creature:
        // wtik moniker sex stage tage pregnant fertile receptive drive13 drives0-2 chem(161 167 48)
        // mate-starts(34) act2-starts(18) kisses matings conceptions(history 8 as mother/father) 
        var profile = profileEvery > 0 ? new StreamWriter(Path.Combine(outDir, "profile.txt")) : null;
        // where.txt: the same line as ds_baseline.py --profile writes from DS (wtik moniker gend cage tage room posx posy driv13 driv9)
        var where = profileEvery > 0 ? new StreamWriter(Path.Combine(outDir, "where.txt")) : null;
        var corpses = profileEvery > 0 ? new StreamWriter(Path.Combine(outDir, "corpses.txt")) : null;
        void Profile()
        {
            foreach (var (id, c) in w.Creatures)
            {
                if (!c.Life.Born || c.Life.State == LifeState.Dead || !w.Bodies.TryGetValue(id, out var b)) continue;
                var r = c.Reproductive;
                if (w.Get(id) is Agent ag)
                    where!.WriteLine(F($"{w.Tick} {c.State.Moniker} {c.Life.Sex} {c.Life.Stage} {c.Life.Age} {w.Map.RoomOf(ag)?.Id ?? -1} {ag.CentreX:0} {ag.CentreY:0} {c.GetDriveLevel(13):0.000} {c.GetDriveLevel(9):0.000} {(c.Life.State is LifeState.Asleep or LifeState.Dreaming ? 1 : 0)}"));
                // the mate counters are the NAME variables of ds_baseline.py's counted scrp 4 0 0 34 (m34s/k/m,
                // stops m34n/g/x/b/d/a, partner asleep at start m34z/w; terr_baseline.py --inject's it), as DS's where.txt; 0 without the counted script
                int s34 = 0, kiss = 0, mate = 0; string stops = "0 0 0 0 0 0 0 0 0";
                if (w.Caos?.Of(id) is { } sa)
                {
                    var nm = sa.Names;
                    int N(string k) => nm.TryGetValue(k, out var v) && v.Type == global::Anima.C2E.Caos.CaosType.Int ? v.Int : 0;
                    // s19: m34y, partner dead at the start
                    (s34, kiss, mate, stops) = (N("m34s"), N("m34k"), N("m34m"), string.Join(' ', "ngxbdazwy".Select(ch => N("m34" + ch))));
                }
                profile!.WriteLine(F($"{w.Tick} {c.State.Moniker} {c.Life.Sex} {c.Life.Stage} {c.Life.Age} {(c.IsPregnant() ? 1 : 0)} {(r.Fertile ? 1 : 0)} {r.ReceptiveToSperm.Value:0.000} {c.GetDriveLevel(13):0.000} {c.GetDriveLevel(0):0.000} {c.GetDriveLevel(1):0.000} {c.GetDriveLevel(2):0.000} {c.GetChemical(161):0.000} {c.GetChemical(167):0.000} {c.GetChemical(48):0.000} {s34} {b.Starts[18]} {kiss} {mate} {stops}"));
            }
            // s19: corpses.txt as ds_baseline.py's: wtik, then (moniker room visi) per dead creature agent still in the world
            corpses!.Write(w.Tick);
            foreach (var (id, c) in w.Creatures)
                if (c.Life.State == LifeState.Dead && w.Get(id) is Agent ag)
                    corpses.Write(F($" {c.State.Moniker} {w.Map.RoomOf(ag)?.Id ?? -1} {(w.Visible(ag) ? 1 : 0)}"));
            corpses.WriteLine();
        }

        var rec = tickrecEvery > 0 ? new TickRec(w, outDir, tickrecEvery, tickrecEco) : null;
        Journal();
        bool extinct = false;
        while (w.Tick < end)
        {
            try { w.RunTick(); }
            catch (Exception e) { crash = $"{e.GetType().Name}: {e.Message} @ tick {w.Tick}"; Console.WriteLine($"crash: {crash}\n{e.StackTrace}"); break; }
            Journal(); HeardTick(); rec?.Tick();
            if (profile != null && w.Tick % profileEvery == 0) Profile();
            if (w.Tick % every == 0)
            {
                proc.Refresh(); peak = Math.Max(peak, proc.PrivateMemorySize64 >> 20);
                int alive = w.Creatures.Values.Count(c => c.Life.State != LifeState.Dead);
                Console.WriteLine(F($"t {w.Tick,8}  alive {alive,2}  eggs {w.EggCount,2}  hatched {w.Hatched,4}  died {dead.Count,4}  ({clock.Elapsed.TotalSeconds:0} s, {peak} MB)"));
                if (Environment.GetEnvironmentVariable("TERR_AGENT_CENSUS") == "1")
                    Console.WriteLine("  agents " + w.Agents.Count + ": " + string.Join(", ", w.Agents.GroupBy(a => (a.Family, a.Genus, a.Species)).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Key.Item1} {g.Key.Item2} {g.Key.Item3}:{g.Count()}")));
                // nobody alive and no egg: nothing more can happen to the population
                if (alive == 0 && w.EggCount == 0) { extinct = true; break; }
            }
        }

        rec?.Dispose(); profile?.Dispose(); where?.Dispose(); corpses?.Dispose();

        // history.json: hist gend/mute/cros/gnus per moniker, events with their stamps
        var hist = new JsonObject();
        foreach (var (mon, events) in w.Histories)
        {
            if (mon.Length == 0) continue;
            var hi = w.HistoryStore.GetCreatureHistory(mon);
            var ev = new JsonArray();
            for (int i = 0; i < events.Count; i++)
            {
                var li = i < hi.Events.Count ? hi.Events[i] : new HistoryStore.LifeEventInfo();
                ev.Add(new JsonArray((int)events[i].Type, events[i].Mon1, events[i].Mon2, li.Tage, world, (long)li.Wtik));
            }
            var g = w.HistoryGeneticData.TryGetValue(mon, out var gd) ? gd : (Genus: 0, Mutations: 0, Crossovers: 0);
            hist[mon] = new JsonObject { ["gend"] = hi.Gender, ["mute"] = g.Mutations, ["cros"] = g.Crossovers, ["gnus"] = g.Genus + 1, ["events"] = ev };
        }
        File.WriteAllText(Path.Combine(outDir, "history.json"), hist.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        organLog.Dispose(); probe?.Dispose(); heard?.Dispose();
        File.WriteAllText(Path.Combine(outDir, "deaths.txt"), journal.ToString());

        // generation as the DS-side recorder counts it: 1 + max(parents) from event 0
        var gen = new Dictionary<string, int>();
        int Gen(string m)
        {
            if (gen.TryGetValue(m, out int v)) return v;
            gen[m] = 0;
            var c0 = (w.Histories.GetValueOrDefault(m) ?? new()).Where(e => e.Type == LifeEventType.Conceived).Take(1).ToList();
            if (c0.Count == 0) return 0;
            var par = new[] { c0[0].Mon1, c0[0].Mon2 }.Where(p => !string.IsNullOrEmpty(p) && w.Histories.ContainsKey(p)).ToList();
            return gen[m] = 1 + (par.Count > 0 ? par.Max(Gen) : 0);
        }
        proc.Refresh(); peak = Math.Max(peak, proc.PrivateMemorySize64 >> 20);
        var info = new JsonObject
        {
            ["run"] = run, ["seed"] = seed.ToString("X"), ["world"] = world, ["target"] = ticks, ["crash"] = crash,
            ["eggs"] = eggs, ["start_tick"] = start,
            // as on the DS side: an extinct run stops there, "extinct" is that tick
            ["tick"] = w.Tick, ["extinct"] = extinct ? w.Tick : null,
            ["wall_s"] = (int)clock.Elapsed.TotalSeconds, ["creatures"] = w.Histories.Keys.Count(k => k.Length > 0),
            ["deaths"] = dead.Count, ["max_generation"] = w.Histories.Keys.Where(k => k.Length > 0).Select(Gen).DefaultIfEmpty(0).Max(),
            ["peak_mb"] = peak,
            ["quirks"] = Anima.C2E.World.C2EWorld.DefaultQuirks.ToString(),   // the fixed engine bugs, "engine" = none
            // every script run error, [family, genus, species, event, message, count], most first
            ["script_errors"] = new JsonArray((w.Caos?.World.ErrorCounts ?? []).OrderByDescending(e => e.Value)
                .Select(e => (JsonNode)new JsonArray(e.Key.F, e.Key.G, e.Key.S, e.Key.E, e.Key.Message, e.Value)).ToArray()),
            // ops not implemented yet, run as a counted no-op, same shape
            ["deferred_ops"] = new JsonArray((w.Caos?.World.DeferredCounts ?? []).OrderByDescending(e => e.Value)
                .Select(e => (JsonNode)new JsonArray(e.Key.F, e.Key.G, e.Key.S, e.Key.E, e.Key.Op, e.Value)).ToArray()),
        };
        File.WriteAllText(Path.Combine(outDir, "run.json"), info.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(F($"run {run}: tick {w.Tick}, {info["creatures"]} creatures, {dead.Count} deaths, gen max {info["max_generation"]}, crash {crash ?? "-"}, {clock.Elapsed.TotalSeconds:0} s -> {outDir}"));
        return crash == null ? 0 : 1;
    }
}
