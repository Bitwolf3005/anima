namespace Anima.Terrarium;

sealed class CaosCommand() : WorldCommand("caos", "run a CAOS case (--inject) on a DS save (--from-save) and print each block's output",
    WorldParts.Save)
{
    // A CAOS case, run the same way on DS so the outputs can be compared. Text up to the first "*@ N" line runs at
    // once as injected CAOS (no OWNR); "*@ N" ticks the world N times, then the next block runs. Prints each block's output.
    public override int Run(string[] args)
    {
        var setup = Setup;
        int at = -1;
        string? injectPath = null, worldsDir = null, saveOut = null;
        bool newMap = false, saveCheck = false, noReload = false;
        var o = Options()
         .Value("--inject", "FILE", "the case", v => injectPath = Path.GetFullPath(v))
         .Value("--worlds", "DIR", "My Worlds for the switcher commands and journal files", v => worldsDir = Path.GetFullPath(v))
         .Int("--at", "start at DS's tick (caos_diff.py records it)", v => at = v)
         .Flag("--no-reload", "ignore \"*@ N reload\" (output must match the run with the reloads)", () => noReload = true)
         .Flag("--new-map", "start from a new world's map (World::Init)", () => newMap = true)
         .Flag("--save-check", "then build a DS save of the world and read it back", () => saveCheck = true)
         .Value("--save-out", "FILE", "--ds-check, and keep the built save", v => { saveOut = Path.GetFullPath(v); saveCheck = true; })
         .Flag("--save-blank", "--ds-check, building creatures' faculties without the template", () => BlankRecords.BlankFacultiesCheck = saveCheck = true);
        if (o.Parse(args) is int code) return code;

        if (setup.FromSave is not { } fromSave || injectPath == null) { Console.Error.WriteLine("caos needs --from-save PATH --inject CASE"); return 2; }
        var cw = new WorldBuilder(setup).NewWorld();
        if (cw.Caos == null) { Console.Error.WriteLine("caos needs a CAOS world"); return 2; }
        cw.GameFolder!.Worlds.Root = worldsDir;
        if (worldsDir != null && string.IsNullOrEmpty(cw.WorldName)) cw.WorldName = Path.GetFileNameWithoutExtension(fromSave);   // journal files (FILE OOPE, PRAY MAKE)
        if (newMap) cw.MapEditor.NewWorld(GameStart.DefaultBackground(cw.GameFolder!.InstallDir));
        // "*@ N xK": the block after it K times;"*@ N reload": after the N ticks, save (WorldFile) and load again (ours only:
        // DS ignores the word, so a case using it checks that our save keeps the state)
        var parsed = new List<(int wait, int reps, bool reload, string src)> { (0, 1, false, "") };
        foreach (var line in File.ReadAllLines(injectPath, System.Text.Encoding.Latin1))
        {
            var t = line.Trim();
            if (t.StartsWith("*@"))
            {
                var f = t[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                parsed.Add((int.Parse(f[0]), f.Length > 1 && f[1].StartsWith('x') ? int.Parse(f[1][1..]) : 1, f.Contains("reload"), ""));
            }
            else parsed[^1] = (parsed[^1].wait, parsed[^1].reps, parsed[^1].reload, parsed[^1].src + line + "\n");
        }
        var blocks = parsed.SelectMany(b => Enumerable.Repeat((b.wait, b.reload, b.src), b.reps)).ToList();
        var vm = new Anima.C2E.Caos.CaosMachine(cw.Caos!.World);
        while (at >= 0 && cw.Tick < at) cw.RunTick();             // --at T: start at DS's tick (caos_diff.py records it)
        foreach (var (wait, reload, src) in blocks)
        {
            for (int i = 0; i < wait; i++) cw.RunTick();
            if (reload && !noReload)
            {
                cw = WorldFile.Load(WorldFile.Save(cw), cw.GameFolder!.InstallDir);
                vm = new Anima.C2E.Caos.CaosMachine(cw.Caos!.World);
            }
            // "scrp F G S E ... endm" sections are installed as event scripts (a CAOS-server scrp request), the rest runs
            var rest = new System.Text.StringBuilder();
            (int f, int g, int s, int e, System.Text.StringBuilder body)? scrp = null;
            foreach (var line in src.Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, @"^\s*scrp\s+(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*$");
                if (m.Success) scrp = (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value), new());
                else if (scrp is { } sc && line.Trim() == "endm")
                {
                    string body = sc.body.ToString();
                    var ccw = cw.Caos!.World;
                    ccw.Scriptorium.Add(new Anima.C2E.Caos.MacroScript(sc.f, sc.g, sc.s, sc.e, ccw.Vm.Compiler.Compile(body), body) { AddressMap = ccw.Vm.Compiler.AddressMap });
                    scrp = null;
                }
                else if (scrp is { } sc2) sc2.body.Append(line).Append('\n');
                else rest.Append(line).Append('\n');
            }
            // "*input TYPE X Y B" (ours only; a comment to DS): an InputManager event for the next ticks (IMSK)
            foreach (var line in src.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("*input ")))
            {
                var f = line[7..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).Concat(new[] { 0, 0, 0 }).ToArray();
                cw.Input.Add(f[0], f[1], f[2], f[3]);
            }
            // "*hand X Y" (ours only): the mouse moves the pointer to world (X, Y) (button hover)
            foreach (var line in src.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("*hand ")))
            {
                var f = line[6..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(double.Parse).ToArray();
                cw.Pointer.Move(f[0], f[1]);
            }
            string run = rest.ToString();
            if (run.Trim().Length == 0) continue;
            string output;
            try { output = vm.Inject(run); }
            catch (Anima.C2E.Caos.CaosException e) { output = $"compile error: {e.Message}"; }
            if (vm.Error != null) output = vm.ErrorText;   // as DS's CAOS server: a run error replaces the block's output
            Console.Write(output.Length > 0 && !output.EndsWith('\n') ? output + "\n" : output);
        }
        foreach (var e in cw.Caos!.Errors().Distinct().Take(10)) Console.WriteLine($"script error: {e}");
        // MUSIC_LOG=1: what TaskMusic told the MusicManager (ours only; no CAOS reads it)
        if (Environment.GetEnvironmentVariable("MUSIC_LOG") == "1")
            Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"music '{cw.MusicState.Track}' latency {cw.MusicState.Latency} mood {cw.MusicState.Mood:0.000} threat {cw.MusicState.Threat:0.000}"));
        return saveCheck ? SaveCheck.Built(cw, fromSave, saveOut) : 0;
    }
}
