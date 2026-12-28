using System.Text.RegularExpressions;
using Anima.C2E.Caos;

namespace Anima.Terrarium;

/// <summary>
/// <c>missing a.cos [b.cos ...]</c>: the CAOS names in DS bootstrap files that the terrarium's VM has no handler for
/// so a port finds them all in one go instead of one run error at a time. Names are taken from the
/// source (comments and strings skipped), two-word ops first (NEW: SIMP, STIM WRIT). A bare file name is looked up in
/// "010 Docking Station" and its Patches folder.
/// </summary>
sealed class MissingCheck() : GameCommand("missing", "CAOS names the VM has no handler for")
{
    public override int Run(string[] args)
    {
        var files = new List<string>();
        if (Options().Args("FILE" + ".cos...", "CAOS files", files).Parse(args) is int code) return code;
        string ds = InstallDir;
        string boot = InstallDirs.For(ds)[InstallDirs.BootstrapDir];
        var w = SaveImport.StartWorld(1);
        var caos = new C2ECaos(w, ds);
        var vm = caos.Vm;
        var syn = vm.Syntax;
        int[] tables = { CaosSyntax.Commands, CaosSyntax.IntRV, CaosSyntax.Variables, CaosSyntax.FloatRV,
                         CaosSyntax.StringRV, CaosSyntax.AgentRV };
        int missingTotal = 0;
        foreach (var arg in files)
        {
            string path = File.Exists(arg) ? arg
                : new[] { "010 Docking Station", "010 Docking Station Patches" }.Select(d => Path.Combine(boot, d, arg))
                    .FirstOrDefault(File.Exists) ?? throw new FileNotFoundException(arg);
            var counts = new SortedDictionary<string, int>();
            foreach (var raw in File.ReadLines(path, CaosSyntax.Latin1))
            {
                string line = Regex.Replace(raw, "\"(\\\\.|[^\"])*\"|\\[[^\\]]*\\]", " ");
                if (line.TrimStart().StartsWith('*')) continue;
                var toks = line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < toks.Length; k++)
                {
                    string t = toks[k].ToUpperInvariant();
                    if (!Regex.IsMatch(t, "^[A-Z_][A-Z0-9_:+#!$]{3}$")) continue;
                    if (Regex.IsMatch(t, "^(VA|OV|MV)[0-9]{2}$")) continue;
                    string? two = k + 1 < toks.Length ? t + " " + toks[k + 1].ToUpperInvariant() : null;
                    bool known = false, handled = false;
                    string name = t;
                    foreach (int tb in tables)
                    {
                        var op = syn.Find(tb, t);
                        if (op == null) continue;
                        known = true;
                        if (op.Params.StartsWith('*') && two != null && syn.Find(op.Subtable, toks[k + 1].ToUpperInvariant()) != null)
                        {
                            name = two;
                            if (vm.Has(op.Subtable, toks[k + 1].ToUpperInvariant())) handled = true;
                        }
                        else if (vm.Has(tb, t)) handled = true;
                    }
                    if (name != t) k++;
                    if (known && !handled) counts[name] = counts.GetValueOrDefault(name) + 1;
                }
            }
            missingTotal += counts.Count;
            Console.WriteLine($"{Path.GetFileName(path)}: {counts.Count} missing" +
                              (counts.Count > 0 ? ": " + string.Join(", ", counts.Select(c => $"{c.Key} x{c.Value}")) : ""));
        }
        return missingTotal == 0 ? 0 : 1;
    }
}
