using System.Text;
using Anima.C2E.Files;

namespace Anima.C2E.Caos;

/// <summary>
/// CosInstaller: inject a .cos file into a world (the constructor @0055B260 via ReadScriptStream). In this
/// order: the removal script (only with <paramref name="remove"/>), every event script in file order
/// (AddScript @0055B4E0: compile, InstallScript replacing any with that classifier; one that doesn't compile
/// ends the injection), then each install piece (ExecuteScripts @0055CA80; ExecuteScript @0055C380: a fresh
/// machine, no OWNR, run to the end; a piece that fails stops the remaining pieces). Bootstrap loading is
/// install + events; JECT flags: 1 remove, 2 events, 4 install. Messages go to <paramref name="log"/>.
/// </summary>
public static class CosInstaller
{
    public static bool Inject(CaosWorld world, string path, bool events = true, bool install = true,
                              bool remove = false, StringBuilder? log = null,
                              Func<int, int, int, int, bool>? skipEvent = null)
    {
        return Inject(world, CosFile.Load(path, remove), Path.GetFileName(path), events, install, remove, log, skipEvent);
    }

    /// <summary>ReadScriptStream over script text held in memory (PRAY INJT: a chunk's "Script N" tag; flags false,false,false
    /// = events + install pieces, no removal script).</summary>
    public static bool InjectText(CaosWorld world, string text, string name, StringBuilder? log = null) =>
        Inject(world, CosFile.Parse(System.Text.Encoding.Latin1.GetBytes(text)), name, true, true, false, log, null);

    static bool Inject(CaosWorld world, CosFile cf, string name, bool events, bool install, bool remove,
                       StringBuilder? log, Func<int, int, int, int, bool>? skipEvent)
    {
        if (remove && !string.IsNullOrEmpty(cf.Remove)) Execute(world, cf.Remove, name, log);
        if (events)
            foreach (var e in cf.Events)
            {
                if (skipEvent?.Invoke(e.Family, e.Genus, e.Species, e.Event) == true) continue;   // a host's choice, not the engine's
                byte[] code;
                try { code = world.Vm.Compiler.Compile(e.Source); }
                catch (CaosException x)
                {
                    log?.AppendLine($"{name}: scrp {e.Family} {e.Genus} {e.Species} {e.Event}: {x.Message}");
                    return false;
                }
                world.Scriptorium.Add(new MacroScript(e.Family, e.Genus, e.Species, e.Event, code, e.Source) { AddressMap = world.Vm.Compiler.AddressMap });
            }
        if (install)
            foreach (string piece in cf.Install)
                if (!Execute(world, piece, name, log)) return false;
        return true;
    }

    /// <summary>Bootstrap loading of one folder (LoadCosFiles @0055ADC0): its .cos files in sorted order.</summary>
    public static void LoadFolder(CaosWorld world, string dir, StringBuilder? log = null)
    {
        foreach (string path in CosFile.FolderFiles(dir)) Inject(world, path, log: log);
    }

    /// <summary>CAOSMachine::FormatErrorPos @004C9980: about 20 characters before the error offset and 30 after, around "{@}".</summary>
    public static string FormatErrorPos(int p, string script)
    {
        int len = script.Length, start = p - 20, window = 50;
        string pre = " ... ", suf = " ... ";
        if (start < 0) { start = 0; pre = " ["; }
        if (len < start + window) { suf = "]"; window = len - start; }
        return pre + script[start..p] + "{@}" + script.Substring(p, Math.Max(0, window - p + start)) + suf;
    }

    static bool Execute(CaosWorld world, string source, string name, StringBuilder? log)
    {
        var m = new CaosMachine(world) { Output = log };
        try { m.Inject(source); }
        catch (CaosException x) { log?.AppendLine($"{name}: install script: {x.Message}"); return false; }
        if (m.Error == null) return true;
        if (name.Length == 0 && m.ErrorSourceOffset >= 0)       // ExecuteScript @0055C380 with no name: message, then FormatErrorPos
        {
            log?.Append(m.Error.Message);   // DS shows no line break here
            log?.Append(FormatErrorPos(m.ErrorSourceOffset, source));
            return false;
        }
        log?.AppendLine($"{name}: install script: {m.ErrorText}");
        return false;
    }

    /// <summary>JECT's lookup (GeneralHandlers::Command_JECT @0046AEE0): the bootstrap folder's subfolders in
    /// sorted order, the first file whose lower-cased name equals the lower-cased argument.</summary>
    public static string? FindBootstrapFile(string bootstrapDir, string file)
    {
        string want = file.ToLowerInvariant();
        foreach (string sub in DirList.Dirs(bootstrapDir).Order(StringComparer.Ordinal))
            foreach (string f in DirList.Files(sub).Order(StringComparer.Ordinal))
                if (Path.GetFileName(f).ToLowerInvariant() == want) return f;
        return null;
    }
}
