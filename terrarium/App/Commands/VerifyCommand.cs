using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

sealed class VerifyCommand() : WorldCommand("verify", "save at --at, reload, run on: must equal the run with no save")
{
    public override int Run(string[] args)
    {
        var setup = Setup;
        int ticks = 72000, at = -1;
        string? outFile = null;
        var o = Options()
         .Int("--ticks", "default 72000", v => ticks = v)
         .Int("--at", "the tick to save and reload at (default half of --ticks)", v => at = v)
         .Value("--out", "FILE", "the final save of the run with no save", v => outFile = v);
        if (o.Parse(args) is int code) return code;

        if (at < 0) at = ticks / 2;
        Func<int> clock = () => 1_000_000_000;              // HIST RTIM is time(NULL): pinned so the runs can match
        var plain = new WorldBuilder(setup).NewWorld(clock);
        var saved = new WorldBuilder(setup).NewWorld(clock);
        while (plain.Tick < ticks) plain.RunTick();
        while (saved.Tick < at) saved.RunTick();
        byte[] s1 = WorldFile.Save(saved);
        var reloaded = WorldFile.Load(s1, setup.InstallDir);
        reloaded.RealWorldTime = clock;
        byte[] s2 = WorldFile.Save(reloaded);
        bool roundTrip = s1.AsSpan().SequenceEqual(s2);
        Console.WriteLine($"saved at tick {at}: {s1.Length} bytes; save of the reloaded world {(roundTrip ? "is identical" : "DIFFERS")}");
        while (reloaded.Tick < ticks) reloaded.RunTick();
        byte[] a = WorldFile.Save(plain), b = WorldFile.Save(reloaded);
        bool same = a.AsSpan().SequenceEqual(b);
        if (outFile != null) File.WriteAllBytes(outFile, a);   // to compare two builds byte for byte
        var c = plain.Creatures.Values.First();
        Console.WriteLine($"tick {ticks}: {c.Life.State}, stage {c.Life.Stage}, fruit eaten {plain.FruitEaten} vs {reloaded.FruitEaten}");
        if (!same)
        {
            int d = 0;
            while (d < Math.Min(a.Length, b.Length) && a[d] == b[d]) d++;
            Console.WriteLine($"FAIL: the reloaded run differs ({a.Length} vs {b.Length} bytes, first difference at byte {d})");
        }
        else Console.WriteLine($"PASS: the reloaded run equals the run with no save ({a.Length} bytes)");
        return same && roundTrip ? 0 : 1;
    }
}
