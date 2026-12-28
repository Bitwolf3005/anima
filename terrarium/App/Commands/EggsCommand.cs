using Anima.C2E.Life.Faculties;

namespace Anima.Terrarium;

sealed class EggsCommand() : WorldCommand("eggs", "per genome in <game>/Docking Station/Genetics, an egg of each sex from the egg layer: PASS if both hatch and live 2,400 ticks on",
    WorldParts.Build)
{
    public override int Run(string[] args)
    {
        var setup = Setup;
        int ticks = 72000;
        var o = Options().Int("--ticks", "per genome, at most (default 72000)", v => ticks = v);
        if (o.Parse(args) is int code) return code;

        // DS's egg layer (Norn Egg layer.cos), once per breed: a fresh map world, the genome's name put on the
        // layer's display (3 3 103 ov91) and one egg of each sex asked for (3 3 102, message 1000), run until
        // both have hatched and 2,400 ticks more; PASS if every hatchling is alive then
        string dir = InstallDirs.For(setup.InstallDir)[InstallDirs.Genetics];
        int failed = 0;
        foreach (string file in GameFiles.EggGenomes(dir).Select(g => g.file))
        {
            var w = new WorldBuilder(setup).MapWorld();
            void Lay(int sex) => new global::Anima.C2E.Caos.CaosMachine(w.Caos!.World).Inject(
                $"enum 3 3 103 sets ov91 \"{file[..^4]}\" next enum 3 3 102 mesg wrt+ targ 1000 {sex} 0 0 next");
            Lay(1);
            int asked = 1;
            uint hatchedAt = 0;
            while (w.Tick < ticks)
            {
                w.RunTick();
                // the layer's script is locked until its egg is out
                if (asked == 1 && w.EggCount == 1) { Lay(2); asked = 2; }
                if (hatchedAt == 0 && w.Hatched >= 2) hatchedAt = w.Tick;
                if (hatchedAt != 0 && w.Tick >= hatchedAt + 2400) break;
            }
            var kids = w.Creatures.Values.ToList();
            bool ok = kids.Count == 2 && kids.All(c => c.Life.State != LifeState.Dead) && kids.Select(c => c.Life.Sex).Order().SequenceEqual(new[] { 1, 2 });
            if (!ok) failed++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {file}: hatched {w.Hatched} by tick {hatchedAt}; "
                              + string.Join(", ", kids.Select(c => $"{c.State.Moniker} {(c.Life.Sex == 1 ? "m" : "f")} genus {c.State.Genus} {c.Life.State}")));
        }
        return failed == 0 ? 0 : 1;
    }
}
