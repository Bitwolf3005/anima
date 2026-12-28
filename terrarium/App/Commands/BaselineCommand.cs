namespace Anima.Terrarium;

/// <summary>Our side of the DS comparisons: one run of the DS baseline.</summary>
sealed class BaselineCommand() : WorldCommand("baseline", "one run of the DS baseline: a DS save (--from-save) for --ticks, files in --out DIR",
    WorldParts.Save)
{
    public override int Run(string[] args)
    {
        var setup = Setup;
        int ticks = 72000, every = 6000, runNo = 1, profileEvery = 0, tickrecEvery = 0, tickrecEco = 0;
        string? outFile = null, injectPath = null;
        var o = Options()
         .Value("--out", "DIR", "where the baseline files go", v => outFile = v)
         .Int("--ticks", "default 72000", v => ticks = v)
         .Int("--every", "default 6000", v => every = v)
         .Int("--run", "the run number", v => runNo = v)
         .Value("--inject", "FILE", "a .cos run on the world's VM before the first tick", v => injectPath = Path.GetFullPath(v))
         .Int("--profile", "profile.txt every N ticks", v => profileEvery = v)
         .Int("--tickrec", "tickrec.bin every N ticks", v => tickrecEvery = v)
         .Int("--tickrec-eco", "ecology sample every N recorded samples", v => tickrecEco = v);
        if (o.Parse(args) is int code) return code;

        if (setup.FromSave == null || outFile == null) { Console.Error.WriteLine("baseline needs --from-save PATH --out DIR"); return 2; }
        var bw = new WorldBuilder(setup).NewWorld();
        if (injectPath != null)
        {   // e.g. scripts that count matings: installed and run as DS's `ject` would
            if (bw.Caos is not { } bc) { Console.Error.WriteLine("--inject needs a CAOS world (--from-save)"); return 2; }
            var log = new System.Text.StringBuilder();
            if (!Anima.C2E.Caos.CosInstaller.Inject(bc.World, injectPath, log: log)) { Console.Error.WriteLine(log.ToString().Trim()); return 2; }
        }
        return Terrarium.Baseline.Run(bw, runNo, setup.Seed, ticks, every, outFile, profileEvery, tickrecEvery, tickrecEco);
    }
}
