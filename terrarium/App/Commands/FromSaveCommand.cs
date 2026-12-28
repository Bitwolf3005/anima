using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

sealed class FromSaveCommand() : WorldCommand("from-save", "load a DS save (--from-save), print the census, run --ticks, print it again",
    WorldParts.Save | WorldParts.Tally)
{
    public override int Run(string[] args)
    {
        var setup = Setup;
        int ticks = 72000;
        long follow = 0;
        string? ovsSpec = null, dumpCreatures = null;
        bool chemsDump = false;
        var o = Options()
         .Int("--ticks", "default 72000", v => ticks = v)
         .Flag("--chems", "print every creature's chemicals at the end", () => chemsDump = true)
         .Value("--dump-creatures", "FILE", "the creatures at load, export schema (SaveExport's creature document)", v => dumpCreatures = Path.GetFullPath(v))
         .Value("--ovs", "\"F G S:I,J\"", "print those OVs at the end", v => ovsSpec = v)
         .Value("--follow", "ID", "print that agent's jumps (> 15 px a tick)", v => follow = long.Parse(v));
        if (o.Parse(args) is int code) return code;
        if (setup.FromSave == null) { Console.Error.WriteLine("from-save needs --from-save PATH"); return 2; }

        var w = new WorldBuilder(setup).NewWorld();
        void Census()
        {
            Console.WriteLine($"tick {w.Tick}:");
            foreach (var g in w.Agents.Where(a => !a.Garbage).GroupBy(a => (a.Family, a.Genus, a.Species)).OrderBy(g => g.Key))
            {
                var sa = g.Where(a => a.Caos != null).Select(a => a.Caos!).ToList();
                Console.WriteLine($"  {g.Key.Family} {g.Key.Genus} {g.Key.Species} ×{g.Count()}: | timer={sa.Count(s => s.Scripts.TimerPeriod != 0)} " +
                                  $"running={sa.Count(s => s.Scripts.Running)} cabin={sa.Count(s => s.A.Vehicle != null)} parts={sa.Where(s => !s.A.Simple).Sum(s => s.A.Parts.Count)}");
            }
            foreach (var a in w.Agents.Where(a => !a.Garbage && a.Kind == Kind.Creature))
            {
                var c = w.Creatures[a.Id];
                Console.WriteLine($"  creature {a.Id} {c.State.Moniker} born={c.Life.Born} state={c.Life.State} stage={c.Life.Stage} tage={c.Life.Age} carrier={a.Carrier} at {a.X:0.0},{a.Y:0.0}");
            }
            foreach (var a in w.Agents.Where(a => !a.Garbage && a.Kind == Kind.Egg))
                Console.WriteLine($"  egg {a.Id} pose={a.Pose} genome={(a.Egg?.Moniker ?? "-")} at {a.X:0.0},{a.Y:0.0}");
            if (w.Caos is { } caos)
            {   // the first 10, then (with --tally) one per script of the tallied scripts, agent and message aside
                var errs = caos.Errors().Distinct().ToList();
                foreach (var e in errs.Take(10)) Console.WriteLine($"  run error: {e}");
                if (setup.TallyPrefix is { } tallyPrefix)
                    foreach (var e in errs.Skip(10).Where(e => e.StartsWith(tallyPrefix)).GroupBy(e => System.Text.RegularExpressions.Regex.Replace(e, @"\(\d+\) ", "")).Select(g => g.First()))
                        Console.WriteLine($"  run error: {e}");
            }
        }
        Census();
        if (dumpCreatures != null)
        {   // tick-0 round trip: each creature in SaveExport's "creature" schema, keyed by UNID (the hand is -2)
            var all = new System.Text.Json.Nodes.JsonObject();
            foreach (var a in w.Agents.Where(a => !a.Garbage && a.Kind == Kind.Creature).OrderBy(a => a.Id))
                all[a.Id.ToString()] = CreatureExport.Dump(w.Creatures[a.Id], id => id == C2EWorld.HandId ? -2 : w.Get(id) != null ? (int)id : null, w.Bodies.GetValueOrDefault(a.Id));
            File.WriteAllText(dumpCreatures, all.ToJsonString());
            Console.WriteLine($"dump-creatures: {all.Count} -> {dumpCreatures}");
        }
        if (ticks > 0)
        {
            long end = w.Tick + ticks;
            long hatched = w.Hatched;
            var fa = follow != 0 ? w.Get(follow) : null;
            (double X, double Y) last = fa != null ? (fa.X, fa.Y) : default;
            int jumps = 0;
            while (w.Tick < end)
            {
                w.RunTick();
                if (fa == null && follow != 0 && w.Get(follow) is Agent na)
                {   // made during the run (a hatchling): follow it from here
                    fa = na; last = (na.X, na.Y);
                    Console.WriteLine(FormattableString.Invariant($"  follow {na.Id} appears tick {w.Tick}: {na.X:0.0},{na.Y:0.0} carrier {na.Carrier}"));
                }
                if (fa != null && jumps < 15 && Math.Max(Math.Abs(fa.X - last.X), Math.Abs(fa.Y - last.Y)) > 15)
                {
                    jumps++;
                    Console.WriteLine(FormattableString.Invariant($"  follow {fa.Id} tick {w.Tick}: {last.X:0.0},{last.Y:0.0} -> {fa.X:0.0},{fa.Y:0.0} v {fa.Vx:0.0},{fa.Vy:0.0} wh {fa.W:0},{fa.H:0} carrier {fa.Carrier} room {w.Map.RoomAt(fa.CentreX, fa.CentreY)?.Id ?? -1}"));
                }
                if (fa != null) last = (fa.X, fa.Y);
                if (w.Hatched != hatched) { hatched = w.Hatched; Console.WriteLine($"  hatch at tick {w.Tick} (hatched {hatched}): " + string.Join(", ",
                    w.Agents.Where(a => !a.Garbage && a.Kind == Kind.Creature).Select(a => $"{a.Id} at {a.X:0.0},{a.Y:0.0}"))); }
            }
            Census();
            // script runs by event (CaosWorld's tally, bootstrap included), "f g s e" starting with --tally
            WorldReport.PrintTally(w, setup.TallyPrefix);
            // --ovs "f g s:i,j,..": those OVs of every agent of that classifier, as read from DS live for comparison
            if (ovsSpec != null)
            {
                var sp = ovsSpec.Split(':');
                var c = sp[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
                var idx = sp[1].Split(',').Select(int.Parse).ToArray();
                foreach (var a in w.Agents.Where(a => !a.Garbage && a.Caos != null && a.Family == c[0] && a.Genus == c[1] && a.Species == c[2]).OrderBy(a => a.Id))
                    Console.WriteLine($"  ovs {a.Id} " + string.Join(" ", idx.Select(i => a.Caos!.OV[i].ToString())));
            }
            // --chems: each creature's chemicals 1..255 (drives are chems 148-167)
            if (chemsDump)
                foreach (var a in w.Agents.Where(a => !a.Garbage && a.Kind == Kind.Creature).OrderBy(a => a.Id))
                    Console.WriteLine($"  chems {a.Id} " + string.Join(" ", Enumerable.Range(1, 255).Select(i =>
                        w.Creatures[a.Id].GetChemical(i).ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
            // every agent's place, to compare with DS (the hand is DS's pointer 2 1 1)
            foreach (var a in w.Agents.Where(a => !a.Garbage).OrderBy(a => a.Id))
                Console.WriteLine(FormattableString.Invariant($"  pos {a.Id} {a.Family} {a.Genus} {a.Species} {a.X:0.00} {a.Y:0.00}"));
        }
        return 0;
    }
}
