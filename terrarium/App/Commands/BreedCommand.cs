using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

sealed class BreedCommand() : WorldCommand("breed", "a male and a female, until an egg hatches (or --ticks): PASS if a hatched child is alive 2,400 ticks later",
                                     WorldParts.All | WorldParts.Tally)
{
    public override int Run(string[] args)
    {
        var setup = Setup;
        setup.Pair = true;   // before Options: no --pair
        int ticks = 400000, every = 6000;
        var o = Options()
            .Int("--ticks", "default 400000", v => ticks = v)
            .Int("--every", "ticks between report lines (default 6000)", v => every = v);
        if (o.Parse(args) is int code) return code;

        var w = new WorldBuilder(setup).NewWorld();
        var start = System.Diagnostics.Stopwatch.StartNew();
        uint hatchedAt = 0;
        int logged = 0;
        while (w.Tick < ticks)
        {
            w.RunTick();
            long seen = w.LogCount;
            if (w.Tick % every == 0)
                foreach (var c in w.Creatures.Values.Where(c => c.Life.State != LifeState.Dead)) RunCommand.Report(w, c);
            for (; logged < seen; logged++)
            {
                string line = w.Log[w.Log.Count - (int)(seen - logged)];
                if (line.Contains("conceived") || line.Contains("laid") || line.Contains("hatched from") || line.Contains("picks up an egg") || line.Contains("died"))
                    Console.WriteLine("  " + line);
            }
            if (hatchedAt == 0 && w.Hatched > 0) hatchedAt = w.Tick;
            if (hatchedAt != 0 && w.Tick >= hatchedAt + 2400) break;
            if (hatchedAt == 0 && w.Creatures.Values.All(c => c.Life.State == LifeState.Dead)) break;
        }
        Console.WriteLine($"{w.Tick} ticks in {start.Elapsed.TotalSeconds:0.0} s; eggs laid {w.EggsLaid}, hatched {w.Hatched}; eaten {w.FruitEaten} fruit and {w.FoodEaten} food");
        var top = w.ScriptsStarted.Select((n, ev) => (n, ev)).Where(p => p.n > 0).OrderByDescending(p => p.n).Take(14);
        Console.WriteLine("scripts started: " + string.Join(", ", top.Select(p => $"{Scripts.Name(p.ev)} {p.n}")));
        WorldReport.PrintTally(w, setup.TallyPrefix);
        var kids = w.Creatures.Values.Where(c => w.Histories.TryGetValue(c.State.Moniker, out var h) && h.Count > 0 && h[0].Type == LifeEventType.Conceived).ToList();
        foreach (var k in kids)
            Console.WriteLine($"child {k.State.Moniker}: {(k.Life.Sex == 1 ? "male" : "female")}, {k.Life.State}, stage {k.Life.Stage}, parents "
                              + string.Join(" + ", w.Histories[k.State.Moniker].Where(e => e.Type == LifeEventType.Conceived).Select(e => $"{e.Mon1} and {e.Mon2}")));
        bool ok = kids.Any(k => k.Life.State != LifeState.Dead);
        Console.WriteLine(ok ? "PASS: a hatched child is alive" : "FAIL: no live hatched child");
        return ok ? 0 : 1;
    }
}
