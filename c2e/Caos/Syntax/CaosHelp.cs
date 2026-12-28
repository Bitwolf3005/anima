using System.Text;

namespace Anima.C2E.Caos;

/// <summary>CAOSDescription's help generators (MANN @004C0500 HelpOnOneCommand, HELP @004C1020 ListAllCommands, APRO @004C12B0
/// Apropos, GetHelpOnOpspec @004C0770, MakeGrandTable @004C27B0), fed by the install's caos.syntax. Checked against DS's help output for every command name.</summary>
public sealed class CaosHelp
{
    public sealed record Op(string Name, string Pretty, string Type, string Params, string ParamNames, string Help, int Category, int Table, int FlowId);

    static readonly string[] TableTypes = { "command", "integer", "variable", "float", "string", "agent" };
    // The three variable entries MakeGrandTable adds after the tables. Their help text is a string in engine.exe, read
    // from the install's copy (the text starts "XX00 to XX99", ends at a NUL); without one, a short description of ours.
    static readonly (string Name, string Fallback)[] Extra =
    {
        ("OVxx", "OV00 to OV99: the 100 variables of @#TARG@. The same as @#MVxx@ on OWNR."),
        ("VAxx", "VA00 to VA99: the 100 local variables of the running script, cleared when it ends."),
        ("MVxx", "MV00 to MV99: the 100 variables of @#OWNR@. The same as @#OVxx@ on TARG."),
    };

    static string[] ExtraHelp(string? engineExe)
    {
        byte[]? exe = engineExe != null && File.Exists(engineExe) ? File.ReadAllBytes(engineExe) : null;
        return Extra.Select(x =>
        {
            if (exe == null) return x.Fallback;
            byte[] key = Encoding.Latin1.GetBytes(x.Name[..2] + "00 to " + x.Name[..2] + "99 are ");
            int i = exe.AsSpan().IndexOf(key);
            if (i < 0) return x.Fallback;
            int end = Array.IndexOf(exe, (byte)0, i);
            return Encoding.Latin1.GetString(exe, i, (end < 0 ? exe.Length : end) - i);
        }).ToArray();
    }

    public readonly List<Op> Grand = new();
    public string[] Categories = Array.Empty<string>();
    public string EngineVersion = "";

    /// <summary>Walks the six main tables in order, each op followed by its sub-command table, as MakeGrandTable does.
    /// <paramref name="engineExe"/>: the install's engine.exe, for the three variable entries' text.</summary>
    public static CaosHelp From(CaosSyntax syntax, string? engineExe = null)
    {
        var extraHelp = ExtraHelp(engineExe);
        var h = new CaosHelp { EngineVersion = syntax.EngineVersion, Categories = syntax.Categories.ToArray() };
        void Walk(int ti, string prefix, string type)
        {
            foreach (var e in syntax.Tables[ti])
            {
                h.Grand.Add(new Op(e.Name, prefix + e.Name, type, e.Params, e.ParamNames, e.Help, e.Category, ti, e.FlowId));
                if (e.Subtable != 0) Walk(e.Subtable, prefix + e.Name + " ", type);
            }
        }
        for (int ti = 0; ti < 6; ti++) Walk(ti, "", TableTypes[ti]);
        for (int k = 0; k < Extra.Length; k++)
            h.Grand.Add(new Op(Extra[k].Name, Extra[k].Name, "variable", "", "", extraHelp[k], Array.IndexOf(h.Categories, "Variables"), 2, 0));
        return h;
    }

    static string TypeName(char c) => c switch
    {
        'i' => "integer", 'f' => "float", 's' => "string", 'a' => "agent", 'v' => "variable", 'b' => "byte-string", 'c' => "condition",
        'd' => "decimal", 'm' => "anything", '#' => "label", '*' => "subcommand", _ => "unknown",
    };

    /// <summary>The help text's markup as the engine converts it: &lt;br&gt; = newline, &lt;p&gt; = blank line, other tags dropped, # and @ dropped.</summary>
    public static string ToText(string help)
    {
        var sb = new StringBuilder();
        StringBuilder? tag = null;
        foreach (char ch in help)
        {
            if (tag != null)
            {
                if (ch == '>') { sb.Append(tag.ToString() switch { "br" => "\n", "p" => "\n\n", _ => "" }); tag = null; }
                else tag.Append(ch);
            }
            else if (ch == '<') tag = new StringBuilder();
            else if (ch != '#' && ch != '@') sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>GetHelpOnOpspec @004C0770.</summary>
    public static string OpSpec(Op e)
    {
        var sb = new StringBuilder().Append(e.Pretty).Append(" (").Append(e.Type).Append(") ");
        var names = e.ParamNames.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int k = 0;
        foreach (char c in e.Params)
        {
            if (c == '-') continue;
            sb.Append(k < names.Length ? names[k] : "").Append(" (").Append(TypeName(c)).Append(") ");
            k++;
        }
        return sb.Append('\n').Append(ToText(e.Help)).ToString();
    }

    /// <summary>MANN: every grand-table op whose pretty name equals the argument (case blind), joined by a blank line.</summary>
    public string Mann(string arg) =>
        string.Join("\n\n", Grand.Where(e => string.Equals(e.Pretty, arg, StringComparison.OrdinalIgnoreCase)).Select(OpSpec));

    IEnumerable<Op> Sorted() => Grand.OrderBy(e => e.Pretty, StringComparer.Ordinal).ThenBy(e => e.Type != "command");

    /// <summary>HELP: the sorted pretty names, each once, then the usage line.</summary>
    public string HelpList()
    {
        var sb = new StringBuilder("CAOS commands are: ");
        string? prev = null;
        foreach (var e in Sorted())
        {
            if (e.Pretty != prev) sb.Append(e.Pretty).Append(' ');
            prev = e.Pretty;
        }
        return sb.Append("\nUse MANN \"command\" and APRO \"search string\" for more information.").ToString();
    }

    /// <summary>APRO: the pretty name of every op (sorted, repeats kept) whose help text contains the lower-cased argument.</summary>
    public string Apro(string arg)
    {
        string a = arg.ToLowerInvariant();
        var sb = new StringBuilder();
        foreach (var e in Sorted())
            if (OpSpec(e).ToLowerInvariant().Contains(a, StringComparison.Ordinal)) sb.Append(e.Pretty).Append(' ');
        return sb.ToString();
    }
}
