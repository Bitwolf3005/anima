namespace Anima.C2E.Caos;

/// <summary>
/// The handler tables (the engine's per-table function arrays: commands @DAT_0060fa64 family,
/// integer r-values @0060fa74, variables @0060fa94, float r-values @0060fac4, string r-values
/// @0060fae4). Handlers are registered by name; ops without one stop the script with an error
/// naming them. Ops whose parameters start with '*' read a sub-op from their sub-table and
/// dispatch to it (NEW: SIMP, PRAY COUN...).
/// </summary>
public sealed class CaosVm
{
    public CaosSyntax Syntax { get; }
    public CaosCompiler Compiler { get; }
    readonly Dictionary<int, Delegate>[] handlers;
    /// <summary>The host's own errors a command raised, as run errors (null: not a run error, it propagates).</summary>
    public Func<Exception, CaosRunError?>? TranslateError;

    public CaosVm(CaosSyntax syntax)
    {
        Syntax = syntax;
        Compiler = new CaosCompiler(syntax);
        handlers = syntax.Tables.Select(_ => new Dictionary<int, Delegate>()).ToArray();
        GeneralHandlers.Register(this);
        AgentHandlers.Register(this);
    }

    public void Command(string name, Action<CaosMachine> h) => Add(CaosSyntax.Commands, name, h);
    public void Int(string name, Func<CaosMachine, int> h) => Add(CaosSyntax.IntRV, name, h);
    public void Float(string name, Func<CaosMachine, float> h) => Add(CaosSyntax.FloatRV, name, h);
    public void String(string name, Func<CaosMachine, string> h) => Add(CaosSyntax.StringRV, name, h);
    public void Agent(string name, Func<CaosMachine, ICaosAgent?> h) => Add(CaosSyntax.AgentRV, name, h);
    public void Variable(string name, Func<CaosMachine, CaosVar> h) => Add(CaosSyntax.Variables, name, h);

    /// <summary>A family of numbered variables (VA00-VA99, OV00-OV99, MV00-MV99): h gets the number.</summary>
    public void Variables(string prefix, Func<CaosMachine, int, CaosVar> h)
    {
        foreach (var op in Syntax.Tables[CaosSyntax.Variables])
            if (op.Name.Length == 4 && op.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && char.IsAsciiDigit(op.Name[2]) && char.IsAsciiDigit(op.Name[3]))
            {
                int n = int.Parse(op.Name[2..]);
                handlers[CaosSyntax.Variables][op.Id] = new Func<CaosMachine, CaosVar>(m => h(m, n));
            }
    }

    /// <summary>"NAME" or "PARENT CHILD" (a sub-command, e.g. "NEW: SIMP").</summary>
    void Add(int table, string name, Delegate h)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var op = Syntax.Find(table, parts[0]) ?? throw new ArgumentException($"no {parts[0]} in table {table}");
        if (parts.Length == 2)
        {
            table = op.Subtable;
            op = Syntax.Find(table, parts[1]) ?? throw new ArgumentException($"no {name} in caos.syntax");
        }
        handlers[table][op.Id] = h;
    }

    /// <summary>Every op (and sub-op, "PARENT CHILD") in the syntax tables with no registered handler (what is still unported).</summary>
    public IEnumerable<(int Table, string Name)> Unhandled()
    {
        foreach (var (tab, ops) in Syntax.Tables.Select((o, i) => (i, o)))
            foreach (var op in tab < 6 ? ops : [])
            {
                if (op.Subtable > 0 && op.Subtable < Syntax.Tables.Count && op.Subtable != tab && op.Params.StartsWith('*'))
                {
                    foreach (var s in Syntax.Tables[op.Subtable])
                        if (!handlers[op.Subtable].ContainsKey(s.Id)) yield return (tab, op.Name + " " + s.Name);
                }
                else if (!handlers[tab].ContainsKey(op.Id)) yield return (tab, op.Name);
            }
    }

    public bool Has(int table, string name) => Syntax.Find(table, name) is { } op && handlers[table].ContainsKey(op.Id);

    internal T Handler<T>(CaosMachine m, int table, int id) where T : Delegate
    {
        if (handlers[table].TryGetValue(id, out var h)) return (T)h;
        var op = Syntax.ById(table, id);
        if (op != null && op.Params.StartsWith('*'))
        {
            int sub = m.ReadU16();
            return Handler<T>(m, op.Subtable, sub);
        }
        string what = op?.Name ?? $"#{id}";
        throw new CaosRunError(CaosRunError.Unsupported, $"'{what}' (table {table}) is not supported");
    }
}
