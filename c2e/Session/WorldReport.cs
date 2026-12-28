namespace Anima.C2E.Session;

/// <summary>What a run prints about its world's scripts.</summary>
static class WorldReport
{
    /// <summary>With --tally: script runs by event (CaosWorld's tally, bootstrap included) whose "f g s e" starts with the prefix.</summary>
    public static void PrintTally(C2EWorld w, string? tallyPrefix)
    {
        if (tallyPrefix == null || w.Caos is not { } caos) return;
        foreach (var (k, t) in caos.World.Tallies.Where(kv => $"{kv.Key.F} {kv.Key.G} {kv.Key.S} {kv.Key.E}".StartsWith(tallyPrefix)).OrderBy(kv => kv.Key))
            Console.WriteLine($"  tally {k.F} {k.G} {k.S} {k.E}: runs {t.Runs} errors {t.Errors}{(t.Errors > 0 ? $" '{t.First}'" : "")}");
    }

    /// <summary>Run errors to the log: those from the boot, then each new one once (-1: install code).</summary>
    public static void LogErrors(C2EWorld w)
    {
        if (w.Caos is not { } caos) return;
        static void Print((int F, int G, int S, int E, string Message) k) =>
            Console.WriteLine($"script error {k.F} {k.G} {k.S} {k.E}: {k.Message}");
        foreach (var k in caos.World.ErrorCounts.Keys) Print(k);
        caos.World.NewError = Print;
    }
}
