using System.Globalization;
using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

/// <summary>`run`: the garden headless, with the probes of past behaviour tasks.</summary>
sealed class RunCommand() : WorldCommand("run", "run a world, print a line every --every ticks; PASS if every starting norn is alive at the end "
                                       + "and no hunger stayed above 0.8 for over 10,000 ticks")
{
    public override int Run(string[] args)
    {
        var builder = new WorldBuilder(Setup);
        int ticks = 72000, every = 6000;
        long agentsAt = -1;
        string? reportPath = null;
        List<uint>? seeds = null;
        var o = Options()
            .Int("--ticks", "default 72000 (an hour of game time)", v => ticks = v)
            .Int("--every", "ticks between report lines (default 6000)", v => every = v)
            .Value("--seeds", "A,B,..", "several seeds (hex), one summary line each", v => seeds = v.Split(',').Select(CommandOptions.Hex).ToList())
            .Value("--agents", "TICK", "print the agents at that tick", v => agentsAt = long.Parse(v))
            .Value("--report", "FILE", "--bootstrap all: the full coverage report", v => reportPath = v);
        if (o.Parse(args) is int code) return code;

        // One seed prints report lines; several (--seeds) print one summary line each.
        var seedList = seeds ?? new List<uint> { Setup.Seed };
        bool quiet = seedList.Count > 1;
        int failed = 0;
        foreach (uint s in seedList)
        {
            Setup.Seed = s;
            var w = builder.NewWorld();
            var adults = w.Creatures.Values.ToList();
            var c = adults[0];
            var diedAt = new Dictionary<Creature, uint>();
            var streak = adults.ToDictionary(x => x, _ => 0);
            var longest = adults.ToDictionary(x => x, _ => (len: 0, drive: 0, end: 0u));
            var illTicks = adults.ToDictionary(x => x, _ => 0);
            var illPeak = adults.ToDictionary(x => x, _ => 0f);
            var start = System.Diagnostics.Stopwatch.StartNew();
            while (w.Tick < ticks && diedAt.Count < adults.Count)
            {
                w.RunTick();
                if (agentsAt == w.Tick && !quiet)   // --agents N: where every non-creature agent is at tick N
                    foreach (var g in w.Agents.Where(g => !g.Garbage && g.Id != C2EWorld.HandId && g.Kind != Kind.Creature && g.Family != 1)
                                              .GroupBy(g => (g.Family, g.Genus, g.Species)))
                        Console.WriteLine($"  {g.Key.Family} {g.Key.Genus} {g.Key.Species} ×{g.Count()}: " + string.Join(" ",
                            g.Take(6).Select(a => $"({a.X:0},{a.Y:0}{(a.Moving ? " m" : "")}{(a.Carrier != 0 ? " c" : "")})")));
                if (agentsAt == w.Tick && !quiet && w.Caos is { } caos)   // and the CAOS run errors so far
                    foreach (var e in caos.Errors().Distinct().Take(10)) Console.WriteLine($"  run error: {e}");
                foreach (var x in adults)
                {
                    if (diedAt.ContainsKey(x)) continue;
                    if (x.Life.State == LifeState.Dead)
                    {
                        diedAt[x] = w.Tick;
                        // the chemicals at death (the highest ten above 0.2), to tell starvation from disease
                        Console.WriteLine($"  {C2EWorld.NameOf(x)} died at {w.Tick}: " + string.Join(" ", Enumerable.Range(1, 255)
                            .Where(k => x.GetChemical(k) > 0.2).OrderByDescending(x.GetChemical).Take(10).Select(k => $"{k}:{x.GetChemical(k):0.00}")));
                        continue;
                    }
                    int d = new[] { 1, 2, 3 }.MaxBy(x.GetDriveLevel);
                    streak[x] = x.GetDriveLevel(d) > 0.8 ? streak[x] + 1 : 0;
                    if (streak[x] > longest[x].len) longest[x] = (streak[x], d, w.Tick);
                    // disease (DS bacteria): antigens 82-89
                    float ag = (float)Enumerable.Range(82, 8).Max(k => x.GetChemical(k));
                    if (ag > 0.1f) illTicks[x]++;
                    if (ag > illPeak[x]) illPeak[x] = ag;
                }
                if (!quiet && (w.Tick % every == 0 || diedAt.ContainsKey(c) && diedAt[c] == w.Tick)) Report(w, c);
            }
            string[] driveName = { "", "protein", "carb", "fat" };
            bool ok = adults.All(x => !diedAt.ContainsKey(x) && longest[x].len <= 10000);
            if (!ok) failed++;
            string who = string.Join("; ", adults.Select(x => $"{C2EWorld.NameOf(x)} {(diedAt.TryGetValue(x, out uint dt) ? $"died {dt}" : "alive")}, longest hunger>0.8 {longest[x].len} ({driveName[longest[x].drive]}, to {longest[x].end}), antigen>0.1 {illTicks[x]} ticks (peak {illPeak[x]:0.00})"))
                         + $"; bacteria {w.Agents.Count(C2EWorld.IsBacterium)}";
            if (builder.BootFiles != null)
            {
                var (summary, full) = Bootstrap.Report(w, builder.BootFiles);
                Console.WriteLine("  " + summary);
                if (w.Cameras.Main is { } cv)                // to compare with live WNDL WNDT WNDR WNDB, META
                    Console.WriteLine($"  camera: metaroom {w.CurrentMetaroom} view {string.Join(" ", cv.Rect)} screen {cv.ScreenW}x{cv.ScreenH}");
                if (reportPath != null)
                    File.WriteAllText(quiet ? Path.ChangeExtension(reportPath, null) + $"-{s:X8}" + Path.GetExtension(reportPath) : reportPath, full);
            }
            Console.WriteLine($"seed {s:X8}: {(ok ? "PASS" : "FAIL")}  {w.Tick} ticks in {start.Elapsed.TotalSeconds:0} s; crops {w.FruitGrown} grown, eaten {w.FruitEaten}+{w.FoodEaten} (script bites {w.ScriptBites}); seeds eaten {w.SeedsEaten}; scripted {string.Join(" ", w.CreatureScriptMsgs.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}"))}  | {who}");
            if (!quiet)
            {
                var top = w.ScriptsStarted.Select((n, ev) => (n, ev)).Where(p => p.n > 0).OrderByDescending(p => p.n).Take(10);
                Console.WriteLine("scripts started: " + string.Join(", ", top.Select(p => $"{Scripts.Name(p.ev)} {p.n}")));
                if (w.HasMap) Console.WriteLine("feet: " + w.Bodies.FootStats);
            }
        }
        if (quiet) Console.WriteLine($"{seedList.Count - failed}/{seedList.Count} seeds pass");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>The report line of one creature (run, breed).</summary>
    public static void Report(C2EWorld w, Creature c)
    {
        w.Bodies.TryGetValue(c.State.Self, out var b);   // a dead creature (its body removed) still reports
        var a = w.Get(c.State.Self);
        int fruit = w.Agents.Count(x => x.Kind == Kind.Fruit);
        string extra = w.Creatures.Count < 2 ? "" : string.Create(CultureInfo.InvariantCulture,
            $"  {c.State.Moniker} it {(w.Get(c.State.It) is Agent t ? t.Kind + "@" + t.X.ToString("0") : "-")} sex {c.GetDriveLevel(13):0.00}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"t {w.Tick,6}  stage {c.Life.Stage} {c.Life.State,-9} x {a?.X ?? 0,5:0}  hunger p{c.GetDriveLevel(1):0.00} c{c.GetDriveLevel(2):0.00} f{c.GetDriveLevel(3):0.00}  tired {c.GetDriveLevel(6):0.00}  sleepy {c.GetDriveLevel(7):0.00}  "
            + $"ATP {c.GetChemical(35):0.00}  energy {c.GetChemical(34):0.00}  wounds {c.GetChemical(90):0.00}  chem4 {c.GetChemical(4):0.00}  fruit {fruit} eaten {w.FruitEaten}+{w.FoodEaten}  doing {(b == null ? "-" : w.Doing(c))}"
            + $"{extra}"));
    }
}
