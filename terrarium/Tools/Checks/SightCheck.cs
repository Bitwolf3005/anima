using System.Globalization;

namespace Anima.Terrarium;

/// <summary>
/// <c>terrarium sight --trace FILE</c>: replays rows recorded live from DS
/// "fx fy tx ty perm seen" (seen: the engine's SEEE, 1/0) through WorldMap.CanPointSeePoint and counts the matches.
/// </summary>
sealed class SightCheck() : Command("sight", "replay the live SEEE rows of --trace on ds-start's map")
{
    public override int Run(string[] args)
    {
        string? tracePath = null;
        var o = Options()
            .Value("--trace", "FILE", "live SEEE rows: fx fy tx ty perm seen", v => tracePath = v);
        if (o.Parse(args) is int code) return code;
        if (tracePath == null) { Console.Error.WriteLine("sight needs --trace FILE"); return 2; }

        var map = SaveImport.StartWorld(1).Map;
        int n = 0, ok = 0, shown = 0;
        foreach (var l in File.ReadAllLines(tracePath))
        {
            var f = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 6 || f[0].StartsWith('#')) continue;
            float P(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
            bool live = f[5] == "1";
            bool model = map.CanPointSeePoint(P(0), P(1), P(2), P(3), int.Parse(f[4]), out bool s) && s;
            if (f.Length >= 9)          // a creature viewer: SkeletalCreature::CanSee's band on the press-point y
            {
                float top = P(6), h = P(7), py = P(8);
                model = model && !(py < (double)top - h) && !((double)h + h + top < py);
            }
            n++;
            if (model == live) ok++;
            else if (shown++ < 15) Console.WriteLine($"  differs: {l}  model {(model ? 1 : 0)}");
        }
        Console.WriteLine($"sight: {ok}/{n} rows match");
        return ok == n ? 0 : 1;
    }
}
