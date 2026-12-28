using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>
/// Byte-for-byte reimplementation of Orderiser::OrderFromCAOS @005060F0: CAOS source to
/// the engine's own bytecode, checked against the bytecode DS produces.
/// </summary>
public sealed class CaosCompiler(CaosSyntax sx)
{
    public const int OpGoto = 16, OpStop = 17;        // table-0 ids the compiler emits itself

    sealed class Block(int type, int pos, string label)
    {
        public int Type = type, Pos = pos;
        public string Label = label;
    }

    List<byte> o = [];
    Lexer lex = new([]);
    Dictionary<string, int> labels = [];
    List<(string Name, int At, int Source)> refs = [];
    List<Block> blocks = [];
    int nblocks;
    Token last;

    /// <summary>DS's lines, used when no <see cref="Catalogue"/> gives them.</summary>
    static readonly string[] EnglishErrors =
    [
        "Syntax error", "Invalid command", "Failed to close block", "Expected a string", "Expected a subcommand",
        "Expected a variable", "Expected numeric rvalue", "Expected agent", "Expected a comparison operator",
        "Label expected", "%s at token '%s'", "Unresolved label \"%s\"", "Already at top level", "Mismatched block type",
        "NEXT without matching ENUM/ESEE/ETCH/EPAS", "UNTL or EVER without matching LOOP", "REPE without matching REPS",
        "Label already defined", "Expected byte string '['", "Value out of valid range (0..255)", "Expected any rvalue",
        "Expected byte or ']'",
    ];

    public Dictionary<string, List<string>>? Catalogue { get; set; }

    public byte[] Compile(string src) => Compile(CaosSyntax.Latin1.GetBytes(src));

    /// <summary>Source offset of each top-level command of the last compile, by its code offset (what the engine's
    /// error position (FormatErrorPos @004C9980) points at).</summary>
    public Dictionary<int, int> CommandOffsets { get; private set; } = [];

    /// <summary>The same pairs as DebugInfo's address-to-source map (CODP, the C2E save), ascending by code address.</summary>
    public IReadOnlyList<(int Address, int Source)> AddressMap => CommandOffsets.OrderBy(p => p.Key).Select(p => (p.Key, p.Value)).ToList();

    public byte[] Compile(byte[] src)
    {
        CommandOffsets = [];
        o = []; lex = new Lexer(src); labels = []; refs = []; blocks = []; nblocks = 0;
        while (true)
        {
            var t = Next();
            if (t.Type == Tk.Eof) { U16(OpStop); break; }
            if (t.Type == Tk.Error) Err(Oe.SyntaxError);
            // the engine looks up the token's text whatever its type
            var op = t.Text is { Length: > 0 } ? sx.Find(CaosSyntax.Commands, t.Text) : null;
            if (op == null) Err(Oe.InvalidCommand);
            CommandOffsets[o.Count] = lex.Start;
            EncodeOp(op!);
        }
        if (blocks.Count > 0) Err(Oe.FailedToClose);
        var code = o.ToArray();
        foreach (var (name, at, source) in refs)
        {
            if (!labels.TryGetValue(name, out int target)) Err(Oe.UnresolvedLabel, name, source);
            BinaryPrimitives.WriteInt32LittleEndian(code.AsSpan(at), target);
        }
        return code;
    }

    Token Next() => last = lex.Next();

    void Err(Oe error, string arg = "", int? at = null)
    {
        var lines = Catalogue?.GetValueOrDefault("orderiser") is { Count: > (int)Oe.ExpectedByte } c ? c : (IReadOnlyList<string>)EnglishErrors;
        static string Fill(string format, params string[] args)
        {
            int n = 0;
            return System.Text.RegularExpressions.Regex.Replace(format, "%s", m => n < args.Length ? args[n++] : m.Value);
        }
        throw new CaosException(Fill(lines[(int)Oe.AtToken], Fill(lines[(int)error], arg), last.Text ?? ""), at ?? lex.Start);
    }

    void U16(int v) { o.Add((byte)v); o.Add((byte)(v >> 8)); }
    void I32(int v) { for (int k = 0; k < 4; k++) o.Add((byte)(v >> (8 * k))); }
    void Plonk(int at, int v) { for (int k = 0; k < 4; k++) o[at + k] = (byte)(v >> (8 * k)); }

    void Str(string s)
    {
        var b = CaosSyntax.Latin1.GetBytes(s);
        int n = Array.IndexOf(b, (byte)0);
        if (n >= 0) b = b[..n];
        o.AddRange(b);
        o.Add(0);
        if (((b.Length + 1) & 1) != 0) o.Add(0);
    }

    void Enter(int type, bool labelled)
    {
        string label = "";
        if (labelled) label = $" block {nblocks++}";      // space: can never clash with a lexer symbol
        blocks.Add(new Block(type, o.Count, label));
    }

    Block Top(int? need = null, Oe mismatch = Oe.MismatchedBlock)
    {
        if (blocks.Count == 0) Err(Oe.AlreadyTopLevel);
        if (need != null && blocks[^1].Type != need) Err(mismatch);
        return blocks[^1];
    }

    void Leave(int type)
    {
        var b = Top(type);
        if (b.Label != "") Define(b.Label);
        blocks.RemoveAt(blocks.Count - 1);
    }

    void Define(string name)
    {
        if (labels.ContainsKey(name)) Err(Oe.LabelDefined);
        labels[name] = o.Count;
    }

    string LabelToken()
    {
        var t = Next();
        if (t.Type != Tk.Symbol) Err(Oe.LabelExpected);
        return t.Text;
    }

    // Orderiser::EncodeOp / SpecialPre/PostProcessing
    void EncodeOp(OpSpec op)
    {
        int f = op.FlowId;
        switch (f)
        {
            case 1: Enter(1, true); break;
            case 2 or 3:
                {
                    var b = Top();
                    U16(OpGoto);
                    refs.Add((b.Label, o.Count, lex.Start));
                    I32(0);
                    Plonk(b.Pos + 2, o.Count);
                    b.Pos = o.Count;
                    break;
                }
            case 4:
                {
                    // ENDI is not checked here; past the end the engine's write is overwritten by what follows
                    int at = Top().Pos + 2;
                    if (at + 4 <= o.Count) Plonk(at, o.Count);
                    break;
                }
            case 5 or 6 or 7 or 15 or 16: Enter(5, false); break;
            case 8: Top(5, Oe.NextWithoutEnum); break;
            case 9: Enter(9, false); break;
            case 10: Top(9, Oe.RepeWithoutReps); break;
            case 11: Enter(11, false); break;
            case 12 or 13: Top(11, Oe.UntlWithoutLoop); break;
        }
        U16(op.Id);

        foreach (char p in op.Params)
        {
            switch (p)
            {
                case '#':
                    {
                        string name = LabelToken();
                        refs.Add((name, o.Count, lex.Start));
                        I32(0);
                        break;
                    }
                case '*':
                    {
                        var t = Next();
                        var sub = t.Type == Tk.Symbol ? sx.Find(op.Subtable, t.Text) : null;
                        if (sub == null) Err(Oe.ExpectedSubcommand);
                        EncodeOp(sub!);
                        break;
                    }
                case '-': I32(0); break;
                case 'a': ExpectAgent(); break;
                case 'b': ByteString(); break;
                case 'c': Condition(); break;
                case 'd' or 'f' or 'i': ExpectNumeric(); break;
                case 'm': Expect(Oe.ExpectedNumeric, [Tag.FloatRV, Tag.IntRV, Tag.StringRV, Tag.AgentRV, Tag.Var], [Tag.Float, Tag.Int, Tag.String]); break;
                case 's': ExpectString(); break;
                case 'v':
                    {
                        var t = Next();
                        var v = t.Type == Tk.Symbol ? sx.Find(CaosSyntax.Variables, t.Text) : null;
                        if (v == null) Err(Oe.ExpectedVariable);
                        EncodeOp(v!);
                        break;
                    }
                default: throw new InvalidOperationException($"unknown param type '{p}'");
            }
        }

        switch (f)
        {
            // on another block LeaveBlock reports 0xd but EncodeOp still succeeds: the block just stays open
            case 4: if (Top().Type == 1) Leave(1); break;
            case 8: Plonk(Top().Pos + 2, o.Count - 2); Leave(5); break;
            case 10: Leave(9); break;
            case 12 or 13: Leave(11); break;
            case 14: Define(LabelToken()); break;
        }
    }

    void ExpectNumeric() => Expect(Oe.ExpectedNumeric, [Tag.FloatRV, Tag.IntRV, Tag.Var], [Tag.Float, Tag.Int]);
    void ExpectString() => Expect(Oe.ExpectedString, [Tag.StringRV, Tag.Var], [Tag.String]);
    void ExpectAgent() => Expect(Oe.ExpectedAgent, [Tag.AgentRV, Tag.Var]);

    /// <summary>Encode one operand; kinds = r-value tags tried in the engine's order.</summary>
    int Expect(Oe error, int[] kinds, int[]? literals = null)
    {
        literals ??= [];
        var t = Next();
        if (t.Type == Tk.Symbol)
        {
            foreach (int k in kinds)
                if (sx.Find(Tag.Table(k), t.Text) is OpSpec op) { U16(k); EncodeOp(op); return k; }
        }
        else if (t.Type == Tk.Int && literals.Contains(Tag.Int)) { U16(Tag.Int); I32(t.I); return Tag.Int; }
        else if (t.Type == Tk.Float && literals.Contains(Tag.Float))
        {
            U16(Tag.Float);
            I32(BitConverter.SingleToInt32Bits(t.F));
            return Tag.Float;
        }
        else if (t.Type == Tk.String && literals.Contains(Tag.String)) { U16(Tag.String); Str(t.Text); return Tag.String; }
        // a lexer error is "Syntax error" except where the engine's Expect*RV does not test for it
        Err(t.Type == Tk.Error && error != Oe.ExpectedNumeric ? Oe.SyntaxError : error);
        return -1;
    }

    void Condition()
    {
        int[] any = [Tag.IntRV, Tag.FloatRV, Tag.StringRV, Tag.AgentRV, Tag.Var];
        int[] anyLit = [Tag.Int, Tag.Float, Tag.String];
        while (true)
        {
            int k = Expect(Oe.ExpectedAny, any, anyLit);   // ExpectAnyRV
            var t = Next();
            if (t.Type != Tk.Cmp) Err(Oe.ExpectedComparison);
            U16(t.I);
            if (k is Tag.String or Tag.StringRV) ExpectString();
            else if (k == Tag.Var) Expect(Oe.ExpectedAny, any, anyLit);
            else if (k == Tag.AgentRV) ExpectAgent();
            else ExpectNumeric();
            t = Next();
            if (t.Type != Tk.Logic) { lex.Backtrack(); U16(0); return; }
            U16(t.I);
        }
    }

    void ByteString()
    {
        if (Next().Type != Tk.LBracket) Err(Oe.ExpectedByteString);
        int at = o.Count;
        I32(0);
        int n = 0;
        while (true)
        {
            var t = Next();
            if (t.Type == Tk.RBracket) { if ((n & 1) != 0) o.Add(0); return; }
            if (t.Type != Tk.Int) Err(Oe.ExpectedByte);
            if (t.I is < 0 or > 255) Err(Oe.ByteRange);
            o.Add((byte)t.I);
            Plonk(at, ++n);
        }
    }
}
