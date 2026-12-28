using Anima.C2E.Life.Faculties;

namespace Anima.Dashboard;

/// <summary>
/// Watching must not change the creature. Two copies of the same creature run side by side:
/// one is run tick by tick and never looked at; the other is single-stepped one update at a
/// time, with the page's info and state documents built after every update and every poke
/// wrapped in the dashboard's before-and-after capture. Both get the same pokes at the same
/// ticks. At the end both must save to the same bytes, with the same random seed.
/// </summary>
static class Verify
{
    public static int Run(Names names, string genome, int sex, uint seed, string name, int ticks)
    {
        var plain = new Sim(names, genome, sex, seed, name);
        var watched = new Sim(names, genome, sex, seed, name);
        int[] chems = { 4, 30, 35, 36, 48, 127, 212, 213 };
        long snapshots = 0, bytes = 0;

        while (plain.Tick < ticks)
        {
            // the same pokes on both, between the same updates
            long u = plain.Updates;
            if (u % 300 == 100) { Feed(plain.C); watched.Apply("feed", () => Feed(watched.C)); }
            if (u % 500 == 250) { Pat(plain.C); watched.Apply("pat", () => Pat(watched.C)); }

            // unwatched: plain ticks until the creature has updated; watched: one step
            long before = plain.Updates;
            while (plain.Updates == before && plain.Tick < ticks + 8) plain.RunTick();
            watched.StepUpdate();
            if (plain.Updates == before) break;                          // died
            if (watched.Tick != plain.Tick) { Console.WriteLine($"FAIL: ticks {watched.Tick} vs {plain.Tick}"); return 1; }
            {
                string s = watched.State(watched.Updates - 10, chems, (int)(snapshots % 8), 0, 0);
                string i = watched.Info();
                bytes += s.Length + i.Length;
                snapshots++;
            }
        }
        byte[] a = CreatureSerializer.Save(plain.C), b = CreatureSerializer.Save(watched.C);
        bool same = a.AsSpan().SequenceEqual(b) && plain.Engine.Idum == watched.Engine.Idum
                    && plain.Engine.InvalidVariables.SequenceEqual(watched.Engine.InvalidVariables);
        Console.WriteLine($"{ticks} ticks, {plain.Updates} updates; {snapshots} snapshots ({bytes / 1024} KB of JSON) "
                          + $"and {watched.Pokes.Count} captured pokes on the watched copy");
        Console.WriteLine($"stage {plain.C.Life.Stage}, age {plain.C.Life.Age}, {plain.C.Life.State}, ATP {plain.C.Biochemistry.Concentrations[35]:0.000}");
        Console.WriteLine(same ? $"watched and unwatched are identical ({a.Length} bytes, idum {plain.Engine.Idum:X8})"
                               : "FAIL: the watched creature differs from the unwatched one");
        return same ? 0 : 1;
    }

    static void Feed(Creature c) => c.Stimulate(79, 1f, from: DashboardWorld.Hand);
    static void Pat(Creature c) => c.Stimulate(1, 1f, from: DashboardWorld.Hand);
}
