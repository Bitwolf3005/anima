using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>The CAOS commands over My Worlds and the journal files (<see cref="WorldList"/>).</summary>
static class WorldBindings
{
    public static void Register(CaosVm vm, C2ECaos h)
    {
        var w = h.W;
        var list = h.Files.Worlds;
        // NWLD @00467040, WRLD string @00467050 / command @004671A0 (App::CreateNewWorld: the folder only), WNTI
        // @00466DA0 (exact match, -1), DELW @00467330, PSWD @00467230 / @00467710, FVWM @004677A0
        vm.Int("NWLD", _ => list.Root == null ? 1 : list.Names().Length);
        string[] All() => list.Root == null ? [w.WorldName ?? ""] : list.Names();
        string At(int i) => All() is var a && i >= 0 && i < a.Length ? a[i]
            : throw new CaosRunError(CaosRunError.BasicException, $"WRLD {i}");
        vm.String("WRLD", m => At(m.FetchInt()));
        vm.Command("WRLD", m => list.Create(m.FetchString()));
        vm.Int("WNTI", m => Array.IndexOf(All(), m.FetchString()));
        vm.Command("DELW", m => list.Delete(m.FetchString()));
        vm.String("PSWD", m =>
        {
            int i = m.FetchInt();
            var a = All();
            if (i < 0 || i >= a.Length) return "";
            return a[i] == w.WorldName && list.Password != null ? list.Password : list.PasswordOf(a[i]);
        });
        vm.Command("PSWD", m => list.Password = m.FetchString());
        vm.String("FVWM", m => WorldList.SafeName(m.FetchString()));
        vm.Command("LOAD", m => list.PendingLoad = m.FetchString());
        vm.Command("QUIT", _ => list.QuitRequested = true);
        vm.Int("BUZZ", _ => list.TickInterval);
        vm.Command("BUZZ", m => list.TickInterval = m.FetchInt());

        // --- journal files. FILE OOPE @00469890 / IOPE @00469CE0 / JDEL @00469690: directory 0 = this world's
        // Journal, 2 = the Journal of GAME "engine_other_world", else the main Journal (beside My Worlds).
        string? JournalPath(int dir, string name)
        {
            string safe = WorldList.SafeName(name);
            if (list.Root == null || safe.Length == 0) return null;
            string? folder = dir switch
            {
                0 => list.Folder(w.WorldName ?? ""),
                2 => list.Folder(h.World.Game.TryGetValue("engine_other_world", out var v) && v.Type == CaosType.String ? v.String : ""),
                _ => Path.GetDirectoryName(Path.GetFullPath(list.Root)),
            };
            return folder == null ? null : Path.Combine(folder, "Journal", safe);
        }
        vm.Command("FILE OOPE", m =>
        {
            int dir = m.FetchInt(); string name = m.FetchString(); bool append = m.FetchInt() == 1;
            m.OpenOutput(JournalPath(dir, name), append);
        });
        vm.Command("FILE OCLO", m => m.CloseOutput());
        vm.Command("FILE IOPE", m =>
        {
            int dir = m.FetchInt();
            m.Input = CaosInput.Open(JournalPath(dir, m.FetchString()));
        });
        vm.Command("FILE OFLU", m => m.FlushOpenOutput());
        // FILE GLOB dir spec @00469260: dir 0 = this world's Journal, else the main Journal; the machine's input stream becomes
        // the count followed by each match (DirectoryScanner returns every FindNextFile name, directories and "." ".." included).
        vm.Command("FILE GLOB", m =>
        {
            int dir = m.FetchInt(); string spec = m.FetchString();
            var names = new List<string>();
            if (JournalPath(dir, "x") is { } probe)
            {
                string folder = Path.GetDirectoryName(probe)!;
                string? sub = Path.GetDirectoryName(spec.Replace('/', '\\'));
                string pattern = Path.GetFileName(spec);
                string at = string.IsNullOrEmpty(sub) ? folder : Path.Combine(folder, sub);
                if (Directory.Exists(at))
                {
                    var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(pattern)
                        .Replace("\\*", ".*").Replace("\\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    var all = new List<string> { ".", ".." };
                    all.AddRange(Directory.GetFileSystemEntries(at).Select(Path.GetFileName)!);
                    // DS lists each match with its path from the game's Docking Station folder (".\My Worlds\<world>\Journal\name")
                    string rel = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(list.Root!))!, at).Replace('/', '\\');
                    names.AddRange(all.Where(n => rx.IsMatch(n)).Select(n => ".\\" + rel + "\\" + n));
                }
            }
            var sb = new System.Text.StringBuilder().Append(names.Count).Append('\n');
            foreach (var n in names) sb.Append(n).Append('\n');
            m.Input = CaosInput.FromText(sb.ToString());
        });
        vm.Command("FILE ICLO", m => m.Input = null);
        vm.Command("FILE JDEL", m =>
        {
            int dir = m.FetchInt();
            if (JournalPath(dir, m.FetchString()) is { } p && File.Exists(p)) File.Delete(p);
        });
        // PRAY MAKE journal_dir journal_name pray_dir pray_name report @00566670: both names go through MakeFilenameSafe; the
        // script is a journal file, the output goes to My Agents (0) or My Creatures (else); PrayHandlers::MakeHelper @005669F0
        // runs PrayBuilder with the journal folder as working directory. Returns 0 for success, the builder's log in report.
        // (The directory choice follows DS's CAOS documentation; the disassembly's directory-type pushes are not yet read.)
        vm.Int("PRAY MAKE", m =>
        {
            int jdir = m.FetchInt(); string jname = m.FetchString(); int pdir = m.FetchInt(); string pname = m.FetchString();
            var report = m.FetchVariable();
            string? script = JournalPath(jdir, jname);
            string? outDir = h.Files.Pray.MainDir(pdir == 0 ? 0 : 1);
            if (script == null || outDir == null || WorldList.SafeName(pname).Length == 0) throw new CaosRunError(0x68, "PRAY MAKE: no directory", "no directory");
            Directory.CreateDirectory(outDir);
            var b = new PrayBuilder(script, Path.Combine(outDir, WorldList.SafeName(pname)), Path.GetDirectoryName(script)!);
            report.Set(b.Output);
            h.Files.Pray.Rescan();
            return b.Successful ? 0 : 1;
        });
        // INNI @004657b0 / INNF @00465820: run error 0x61 without an input stream; a failed read gives 0
        vm.Int("INNI", m => m.Input?.Int() ?? throw new CaosRunError(0x61, "no input stream"));
        vm.Float("INNF", m => m.Input?.Float() ?? throw new CaosRunError(0x61, "no input stream"));
        vm.Int("INOK", m => m.Input is { Good: true } ? 1 : 0);
        // INNL @00465860: run error 0x61 without an input stream
        vm.String("INNL", m => m.Input?.Line() ?? throw new CaosRunError(0x61, "no input stream"));
    }
}
