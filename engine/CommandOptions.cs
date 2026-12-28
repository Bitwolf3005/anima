using System.Globalization;

namespace Anima.Engine;

/// <summary>The options one command takes. Anything else on its command line is an error; --help lists them.
/// <paramref name="usage"/> is how the command is called ("terrarium run", "host"); it starts help and error lines.</summary>
public sealed class CommandOptions(string usage, string summary)
{
    readonly List<(string Name, string Arg, string Help, Action<string> Set)> list = new();
    (string Name, List<string> Into)? rest;
    (string Arg, string Help, List<string> Into, int Min)? positional;

    public CommandOptions Value(string name, string arg, string help, Action<string> set) { list.Add((name, arg, help, set)); return this; }

    public CommandOptions Int(string name, string help, Action<int> set) => Value(name, "N", help, v => set(int.Parse(v)));

    public CommandOptions Flag(string name, string help, Action set) { list.Add((name, "", help, _ => set())); return this; }

    /// <summary>An option that takes everything after it.</summary>
    public CommandOptions Rest(string name, string arg, string help, List<string> into)
    {
        list.Add((name, arg, help, _ => { }));
        rest = (name, into);
        return this;
    }

    /// <summary>Arguments that are not options (no leading '-'), at least <paramref name="min"/> of them.</summary>
    public CommandOptions Args(string arg, string help, List<string> into, int min = 1)
    {
        positional = (arg, help, into, min);
        return this;
    }

    /// <summary>null: go on; else the exit code (0 after --help, 2 after an error).</summary>
    public int? Parse(string[] args)
    {
        for (int k = 0; k < args.Length; k++)
        {
            string name = args[k];
            if (name == "--help") { Help(); return 0; }
            if (positional is { } p && !name.StartsWith('-')) { p.Into.Add(name); continue; }
            var o = list.Find(o => o.Name == name);
            if (o.Name == null) return Fail($"{usage}: unknown option {name} ({usage} --help)");
            if (rest is { } r && r.Name == name) { r.Into.AddRange(args[(k + 1)..]); break; }
            if (o.Arg != "" && k + 1 >= args.Length) return Fail($"{usage}: {name} needs {o.Arg}");
            try { o.Set(o.Arg == "" ? "" : args[++k]); }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException or IndexOutOfRangeException)
            { return Fail($"{usage}: {name}: {e.Message}"); }
        }
        if (positional is { } q && q.Into.Count < q.Min)
            return Fail($"{usage}: needs {q.Arg} ({usage} --help)");
        return null;
    }

    public static uint Hex(string v) => uint.Parse(v, NumberStyles.HexNumber);

    static int Fail(string message) { Console.Error.WriteLine(message); return 2; }

    void Help()
    {
        string args = positional is { } p ? p.Arg + " " : "";
        Console.WriteLine($"{usage} {args}[options]: {summary}");
        if (positional is { } q) Console.WriteLine($"  {q.Arg,-24} {q.Help}");
        foreach (var o in list) Console.WriteLine($"  {(o.Name + " " + o.Arg).TrimEnd(),-24} {o.Help}");
    }
}
