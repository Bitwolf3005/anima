using System.Globalization;

namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium physics [--cases FILE] [-v]</c>: replays the live traces listed in
/// the cases file (traces recorded from DS itself) through <see cref="PhysicsCore"/>.
/// PASS when every tick's centre and every collision velocity match. The map is ds-start's.
/// </summary>
sealed class PhysicsCheck() : Command("physics", "replay the live physics traces")
{
    public override int Run(string[] args)
    {
        string root = FindRoot();
        string cases = Path.Combine(root, "tools", "phys_cases.txt");
        bool verbose = false;
        var o = Options()
            .Value("--cases", "FILE", "the traces (default tools/phys_cases.txt)", v => cases = v)
            .Flag("-v", "show each differing tick", () => verbose = true);
        if (o.Parse(args) is int code) return code;
        var map = SaveImport.StartWorld(1).Map;   // ds-start's own map, as the other checks use
        int n = 0, good = 0;
        foreach (var line in File.ReadLines(cases))
        {
            if (line.Trim().Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string trace = Path.Combine(root, "build", "phys", parts[0]);
            if (!File.Exists(trace)) { Console.WriteLine($"{parts[0]}: missing (record it again)"); continue; }
            n++;
            if (Replay(map, trace, parts.Skip(1).ToArray(), verbose)) good++;
        }
        Console.WriteLine($"physics (C#): {good}/{n} traces PASS");
        return n > 0 && good == n ? 0 : 1;
    }

    static string FindRoot()
    {
        for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "tools", "phys_cases.txt"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }

    static bool Replay(WorldMap map, string trace, string[] flags, bool verbose)
    {
        var o = new Dictionary<string, double> { ["vx"] = 0, ["vy"] = 0, ["accg"] = 4, ["w"] = 56, ["h"] = 36, ["perm"] = 50,
                                                 ["elas"] = 20, ["fric"] = 100, ["aero"] = 3, ["attr"] = 192 };
        for (int k = 0; k + 1 < flags.Length; k += 2) o[flags[k].TrimStart('-')] = double.Parse(flags[k + 1], CultureInfo.InvariantCulture);
        int w = (int)o["w"], h = (int)o["h"];
        var rows = File.ReadAllLines(trace).Skip(1).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        var init = rows.First(r => r[0] == "I");
        var a = new PhysBody
        {
            X = PhysicsCore.F(D(init[2]) - w / 2), Y = PhysicsCore.F(D(init[3]) - h / 2),
            Vx = PhysicsCore.F(o["vx"]), Vy = PhysicsCore.F(o["vy"]), W = w, H = h, Perm = (int)o["perm"], Attr = (int)o["attr"],
        }.Set(o["accg"], (int)o["aero"], (int)o["elas"], (int)o["fric"]);
        int bad = 0;
        var events = new List<PhysHit>();
        var tickEv = new List<PhysHit>();
        foreach (var r in rows.Where(r => r[0] == "T"))
        {
            tickEv.Clear();
            PhysicsCore.Move(map, a, tickEv);
            if (tickEv.Count > 0) events.Add(tickEv[^1]);            // one collision message a tick, the last hit
            double gx = PhysicsCore.F(a.X + w / 2), gy = PhysicsCore.F(a.Y + h / 2);
            double wx = D(r[2]), wy = D(r[3]);
            bool ok = Math.Abs(gx - wx) < 5e-7 * Math.Max(1, Math.Abs(wx)) && Math.Abs(gy - wy) < 5e-7 * Math.Max(1, Math.Abs(wy));
            if (!ok || verbose)
                Console.WriteLine($"tick {r[1]}: model {gx:F6},{gy:F6} live {wx:F6},{wy:F6} v {a.Vx:F6},{a.Vy:F6}" + (ok ? "" : "  MISMATCH"));
            if (!ok && ++bad >= 3) break;
        }
        var live = rows.Where(r => r[0] == "C").Select(r => (D(r[2]), D(r[3]))).ToList();
        bool evOk = live.Count == events.Count && live.Zip(events).All(p =>
            Math.Abs(p.First.Item1 - p.Second.Vx * 16777216.0) < 0.5 && Math.Abs(p.First.Item2 - p.Second.Vy * 16777216.0) < 0.5);
        if (!evOk) Console.WriteLine($"  collisions differ: live {live.Count}, model {events.Count}");
        bool pass = bad == 0 && evOk;
        if (!pass || verbose) Console.WriteLine($"{Path.GetFileName(trace)}: {(pass ? "PASS" : "FAIL")} ({live.Count} collisions)");
        return pass;
    }
}
