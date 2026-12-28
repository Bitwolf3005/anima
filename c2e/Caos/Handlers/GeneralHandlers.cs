using System.Text;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>
/// Flow, variables, arithmetic, strings and output: GeneralHandlers.obj and the CAOSMachine
/// commands, ported from the engine's decompile.
/// </summary>
public static class GeneralHandlers
{
    public static void Register(CaosVm vm)
    {
        Flow(vm);
        Vars(vm);
        Arithmetic(vm);
        Strings(vm);
    }

    // ---- flow

    static void Flow(CaosVm vm)
    {
        vm.Command("DOIF", DoIf);
        vm.Command("ELIF", DoIf);
        vm.Command("ELSE", m => m.Ip += 4);                    // skips its jump slot
        vm.Command("ENDI", _ => { });
        vm.Command("GOTO", m => m.Ip = m.ReadI32());
        vm.Command("GSUB", m => { int to = m.ReadI32(); m.Push(m.Ip); m.Ip = to; });
        vm.Command("RETN", m => m.Ip = m.Pop());
        vm.Command("SUBR", m => m.Stop());                     // running into a subroutine ends the script
        vm.Command("STOP", m => m.Stop());

        vm.Command("REPS", m =>                                // @00463E30
        {
            int n = m.FetchInt();
            if (n < 1) throw new CaosRunError(CaosRunError.BadRepeat, "Repeat count is less than one");
            m.Push(m.Ip);
            m.Push(n);
        });
        vm.Command("REPE", m =>                                // @00464000
        {
            int n = m.Pop() - 1, at = m.Pop();
            if (n != 0) { m.Push(at); m.Push(n); m.Ip = at; }
        });
        vm.Command("LOOP", m => m.Push(m.Ip));
        vm.Command("UNTL", m =>                                // @00464280
        {
            int at = m.Pop();
            if (!m.Evaluate()) { m.Push(at); m.Ip = at; }
        });
        vm.Command("EVER", m => { int at = m.Pop(); m.Push(at); m.Ip = at; });

        vm.Command("ENUM", m =>                                // @004637C0
        {
            int next = m.ReadI32();
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            EnumAgents(m, next, m.Host.FindByFgs(f, g, s));
        });
        vm.Command("NEXT", m =>                                // @00463D00
        {
            int body = m.Pop(), n = m.Pop();
            if (n < 1) { m.Targ = m.Owner; return; }
            var a = m.Handles[^1];
            m.Handles.RemoveAt(m.Handles.Count - 1);
            m.Targ = a;
            m.Push(n - 1);
            m.Push(body);
            m.Ip = body;
        });

        vm.Command("INST", m => m.Inst = true);
        vm.Command("SLOW", m => m.Inst = false);
        vm.Command("LOCK", m => m.Lock = true);
        vm.Command("UNLK", m => m.Lock = false);
        vm.Command("WAIT", m =>                                // @00464430
        {
            if (!m.IsBlocked)
            {
                int n = m.FetchInt();
                m.Push(n < 1 ? 1 : n);
                m.Block();
                return;
            }
            int left = m.Pop() - 1;
            if (left == 0) m.UnBlock();
            else m.Push(left);
        });
    }

    static void DoIf(CaosMachine m)                            // @00463750
    {
        int to = m.ReadI32();
        if (!m.Evaluate()) m.Ip = to;
    }

    /// <summary>
    /// The ENUM family after the agents are found: push them on the handle stack, then the count and
    /// the body's ip, and jump to NEXT. NEXT pops from the back, so the list is walked backwards.
    /// </summary>
    /// <summary>
    /// CAOS inline sttr p1 p2 commands throws catches report (StringRV_CAOS @004677C0, tails @00467E76/@004683DD,
    /// try map FuncInfo @005BB9B8). The text is cut at each "endm" outside quotes (every '"' toggles: the
    /// backslash count starts on the quote itself, so it is always 0); after a cut, leading spaces are dropped.
    /// Chunks in order: "scrp f g s e body" is compiled and installed (InstallScript); others are compiled and run
    /// to the end in one fresh machine (UpdateVM -1): sttr 0 = no OWNR, FROM a null agent; else the caller's OWNR and
    /// FROM. inline copies PART, TARG and VA00-99 in and back (CopyBasicState @004C7B90). One output stream for all
    /// chunks is the result. Failures: compile error → "###", report = the compiler's message; a thrown error in
    /// cutting (sid 0x44), compiling (0x45), a bad scrp header (0x46), an install refused (0x47) → throws ? run error
    /// sid : report = sid, "***"; a run error → catches ? "###", report = its text : passed on to the caller
    /// (other exceptions: report "Unknown Exception"). No copy-back after a run error.
    /// </summary>
    static string StringRvCaos(CaosMachine m)
    {
        int inline_ = m.FetchInt(), sttr = m.FetchInt();
        var p1 = new CaosVar(); p1.Set(m.FetchGeneric());
        var p2 = new CaosVar(); p2.Set(m.FetchGeneric());
        string text = m.FetchString();
        int throws = m.FetchInt(), catches = m.FetchInt();
        CaosVar report = m.FetchVariable();

        string Fail(int sid)
        {
            if (throws != 0) throw new CaosRunError(sid, $"CAOS: error {sid}");
            report.Set(sid);
            return "***";
        }

        var chunks = new List<string>();
        while (text != "")
        {
            int pos = 0;
            bool quoted = false;
            while (pos < text.Length)
            {
                if (text[pos] == '"') { quoted = !quoted; pos++; continue; }
                if (string.CompareOrdinal(text, pos, "endm", 0, 4) == 0 && pos + 4 <= text.Length && !quoted) break;
                pos++;
            }
            chunks.Add(text[..pos]);
            if (pos < text.Length) pos += 4;
            text = text[pos..];
            if (text != "") text = text.TrimStart(' ');
        }

        var output = new StringBuilder();
        var child = new CaosMachine(m.World) { Output = output };
        foreach (string chunk in chunks)
        {
            if (chunk.StartsWith("scrp", StringComparison.Ordinal))
            {
                if (!ScrpHeader(chunk, out int f, out int g, out int s, out int e, out int bodyAt)) return Fail(0x46);
                byte[] code;
                try { code = m.Vm.Compiler.Compile(chunk[bodyAt..]); }
                catch (CaosException x) { report.Set(x.Message); return "###"; }
                if (!m.World.Scriptorium.Install(new MacroScript(f, g, s, e, code, chunk[bodyAt..]) { AddressMap = m.Vm.Compiler.AddressMap })) return Fail(0x47);
                continue;
            }
            MacroScript script;
            try { script = new MacroScript(0, 0, 0, 0, m.Vm.Compiler.Compile(chunk), chunk); }
            catch (CaosException x) { report.Set(x.Message); return "###"; }
            if (sttr == 0) child.Start(script, null, CaosVar.Of((ICaosAgent?)null), p1, p2);
            else child.Start(script, m.Owner, m.From, p1, p2);
            if (inline_ != 0) CopyBasicState(m, child);
            try { child.Update(-1); }
            catch (Exception x) when (x is not CaosRunError)
            {
                if (catches == 0) throw;
                report.Set("Unknown Exception");
                return "###";
            }
            if (child.Error is { } err)
            {
                if (catches == 0) throw err;
                report.Set(err.Message);
                return "###";
            }
            if (inline_ != 0) CopyBasicState(child, m);
            child.Stop();
        }
        return output.ToString();
    }

    /// <summary>CAOSMachine::CopyBasicState @004C7B90: PART (+0x84), TARG (+0x64), VA00-99.</summary>
    static void CopyBasicState(CaosMachine from, CaosMachine to)
    {
        to.Part = from.Part;
        to.Targ = from.Targ;
        for (int i = 0; i < 100; i++) to.VA[i].Set(from.VA[i]);
    }

    /// <summary>The scrp chunk's header as StringRV_CAOS reads it from an istringstream: a word, then four
    /// unsigned longs (strtoul-style, a sign allowed); the body is the rest from the stream's position.</summary>
    static bool ScrpHeader(string chunk, out int f, out int g, out int s, out int e, out int bodyAt)
    {
        f = g = s = e = 0;
        int p = 4;                                   // the word: "scrp" plus any non-space after it
        while (p < chunk.Length && !char.IsWhiteSpace(chunk[p])) p++;
        var v = new int[4];
        for (int k = 0; k < 4; k++)
        {
            while (p < chunk.Length && char.IsWhiteSpace(chunk[p])) p++;
            int start = p;
            if (p < chunk.Length && (chunk[p] == '-' || chunk[p] == '+')) p++;
            int digits = p;
            while (p < chunk.Length && chunk[p] >= '0' && chunk[p] <= '9') p++;
            if (p == digits) { bodyAt = 0; return false; }
            v[k] = (int)(uint)long.Parse(chunk[start..p], CultureInfo.InvariantCulture);
        }
        (f, g, s, e, bodyAt) = (v[0], v[1], v[2], v[3], p);
        return true;
    }

    public static void EnumAgents(CaosMachine m, int next, IEnumerable<ICaosAgent> agents)
    {
        int n = 0;
        foreach (var a in agents) { m.Handles.Add(a); n++; }
        m.Push(n);
        m.Push(m.Ip);
        m.Ip = next;
    }

    // ---- variables and agents

    static void Vars(CaosVm vm)
    {
        vm.Variables("VA", (m, n) => m.VA[n]);
        vm.Variables("OV", (m, n) => m.Target.OV[n]);
        vm.Variables("MV", (m, n) => (m.Owner ?? throw new CaosRunError(CaosRunError.InvalidAgentHandle, "no OWNR")).OV[n]);
        // AVAR @00453960: agent, then index; a null handle is ThrowInvalidAgentHandle(9) after both are fetched. The
        // engine returns Agent+0x2A8+i*0x14 with no range check (outside 0..99 it aliases other agent fields); we throw.
        vm.Variable("AVAR", m =>
        {
            var a = m.FetchAgent();
            int i = m.FetchInt();
            if (a == null) throw new CaosRunError(CaosRunError.NullAgentHandle, "AVAR on a null agent");
            if ((uint)i >= (uint)a.OV.Length) throw new CaosRunError(CaosRunError.InvalidTarget, $"AVAR index {i} out of 0..99 (engine reads past OV99)");
            return a.OV[i];
        });
        vm.Variable("FROM", m => m.From);
        vm.Variable("_P1_", m => m.P1);
        vm.Variable("_P2_", m => m.P2);
        vm.Agent("TARG", m => m.Targ);
        vm.Agent("OWNR", m => m.Owner);
        vm.Agent("_IT_", m => m.It);
        vm.Agent("NULL", _ => null);
        vm.Command("TARG", m => m.Targ = m.FetchAgent());
        vm.Command("SETA", m => { var v = m.FetchVariable(); v.Set(m.FetchAgent()); });
        vm.Int("UNID", m => m.Target.Unid);
        vm.Int("RAND", m => { int a = m.FetchInt(), b = m.FetchInt(); return m.Host.Rand(a, b); });
        vm.Int("TYPE", m => m.FetchGeneric() switch
        {
            { Type: CaosType.Int } => 0, { Type: CaosType.Float } => 1, { Type: CaosType.String } => 2,
            var v => v.Agent?.AgentType ?? -1,   // @00457400
        });
    }

    // ---- arithmetic (@00462C90 ADDV .. @004636E0 SETV)

    static void Arithmetic(CaosVm vm)
    {
        vm.Command("SETV", m =>
        {
            var v = m.FetchVariable();
            if (m.FetchNumeric(out int i, out float f)) v.Set(i); else v.Set(f);
        });
        vm.Command("ADDV", m => Arith(m, (a, b) => a + b, (a, b) => a + b, false));
        vm.Command("SUBV", m => Arith(m, (a, b) => a - b, (a, b) => a - b, false));
        vm.Command("MULV", m => Arith(m, (a, b) => a * b, (a, b) => a * b, false));
        vm.Command("DIVV", m => Arith(m, (a, b) => a / b, (a, b) => a / b, true));
        vm.Command("MODV", m => IntOp(m, (a, b) => b == 0 ? throw DivZero() : a % b));
        vm.Command("ANDV", m => IntOp(m, (a, b) => a & b));
        vm.Command("ORRV", m => IntOp(m, (a, b) => a | b));
        vm.Command("NEGV", m =>
        {
            var v = m.FetchVariable();
            if (v.Type == CaosType.Float) v.Set(-v.Float);
            else if (v.Type == CaosType.Int) v.Set(-v.Int);
            else throw new CaosRunError(CaosRunError.NotNumeric, "NEGV of a non-number");
        });
        // ABSV @004634B0: a float stays a float (fabs), an int is (x ^ x>>31) - x>>31 (INT_MIN stays), else 0x1C
        vm.Command("ABSV", m =>
        {
            var v = m.FetchVariable();
            if (v.Type == CaosType.Float) v.Set(MathF.Abs(v.Float));
            else if (v.Type == CaosType.Int) v.Set(unchecked((v.Int ^ (v.Int >> 31)) - (v.Int >> 31)));
            else throw new CaosRunError(CaosRunError.NotNumeric, "ABSV of a non-number");
        });
        vm.Command("NOTV", m => { var v = m.FetchVariable(); v.Set(~v.Int); });

        vm.Int("FTOI", m => CaosFormat.RoundToInt(m.FetchFloat()));
        vm.Float("ITOF", m => m.FetchFloat());               // @00468D30: FetchFloatRV (a float passes through)
        vm.Float("SQRT", m => MathF.Sqrt(m.FetchFloat()));
        vm.Float("SIN_", m => (float)Math.Sin(m.FetchFloat() * Math.PI / 180));
        vm.Float("COS_", m => (float)Math.Cos(m.FetchFloat() * Math.PI / 180));
        vm.Float("TAN_", m => (float)Math.Tan(m.FetchFloat() * Math.PI / 180));
        vm.Float("ASIN", m => (float)(Math.Asin(m.FetchFloat()) * 180 / Math.PI));
        vm.Float("ACOS", m => (float)(Math.Acos(m.FetchFloat()) * 180 / Math.PI));
        vm.Float("ATAN", m => (float)(Math.Atan(m.FetchFloat()) * 180 / Math.PI));
    }

    /// <summary>C-locale tolower/toupper per character: only A-Z / a-z change.</summary>
    static string AsciiCase(string s, bool upper) => string.Create(s.Length, (s, upper), static (span, st) =>
    {
        for (int k = 0; k < span.Length; k++)
        {
            char c = st.s[k];
            span[k] = st.upper ? (c is >= 'a' and <= 'z' ? (char)(c - 32) : c) : (c is >= 'A' and <= 'Z' ? (char)(c + 32) : c);
        }
    });

    static CaosRunError DivZero() => new(CaosRunError.DivideByZero, "Division by Zero");

    /// <summary>
    /// ADDV/SUBV/MULV/DIVV: an integer variable stays integer with an integer operand and becomes a
    /// float with a float one; a float variable stays float. Anything else is read as a float (error).
    /// </summary>
    static void Arith(CaosMachine m, Func<int, int, int> fi, Func<float, float, float> ff, bool div)
    {
        var v = m.FetchVariable();
        bool isInt = m.FetchNumeric(out int i, out float f);
        if (div && (isInt ? i == 0 : f == 0)) throw DivZero();
        if (v.Type == CaosType.Int)
        {
            if (isInt) v.Set(fi(v.Int, i));
            else v.Set(ff(v.Int, f));
        }
        else v.Set(ff(v.Float, isInt ? i : f));
    }

    /// <summary>MODV/ANDV/ORRV: integer variable (error 0x10 otherwise) and integer operand.</summary>
    static void IntOp(CaosMachine m, Func<int, int, int> op)
    {
        var v = m.FetchVariable();
        if (v.Type != CaosType.Int) throw new CaosRunError(CaosRunError.NotInteger, "Value is not an integer");
        int a = v.Int;
        v.Set(op(a, m.FetchInt()));
    }

    // ---- strings and output

    static void Strings(CaosVm vm)
    {
        vm.Command("SETS", m => { var v = m.FetchVariable(); v.Set(m.FetchString()); });
        vm.Command("ADDS", m =>
        {
            var v = m.FetchVariable();
            string s = v.String;
            v.Set(s + m.FetchString());
        });
        // OUTS/OUTV/OUTX (@00465670/@00465730/@00465210) fetch the parameter first, then write only if the machine
        // has an output stream. Don't write `m.Output?.Append(m.Fetch...())`: `?.` skips the fetch when Output is
        // null (event scripts), leaving the IP inside the parameter.
        vm.Command("OUTV", m =>
        {
            string s = m.FetchNumeric(out int i, out float f) ? i.ToString(CultureInfo.InvariantCulture) : CaosFormat.Float(f);
            m.Output?.Append(s);
        });
        vm.Command("SCRX", m =>                                      // @00464630 -> Scriptorium::ZapScript @0050A3D0, exact classifier
        {                                                            // a script still running is locked: run error 13
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt(), e = m.FetchInt();
            if (!m.World.Scriptorium.Zap(f, g, s, e) && m.World.Scriptorium.FindExact(f, g, s, e) != null)
                throw new CaosRunError(CaosRunError.ScriptLocked, $"SCRX {f} {g} {s} {e}: script is running", f, g, s, e);
        });
        vm.Command("OUTS", m => { string s = m.FetchString(); m.Output?.Append(s); });
        vm.Command("OUTX", m => { string s = m.FetchString(); m.Output?.Append('"').Append(s).Append('"'); });
        vm.String("VTOS", m => m.FetchNumeric(out int i, out float f)
            ? i.ToString(CultureInfo.InvariantCulture) : CaosFormat.Float(f));
        vm.Int("STRL", m => m.FetchString().Length);
        vm.String("SUBS", m =>
        {
            string s = m.FetchString();
            int start = m.FetchInt(), count = m.FetchInt();      // 1-based
            return s.Substring(start - 1, count);
        });
        // CHAR @004663C0 / @004664B0: 1-based byte of the string, signed on read (run error 0x20 outside 1..length);
        // the command sets that byte in a string variable (0x12 if not a string; 0x20 index, 0x21 value outside 0..255)
        vm.Int("CHAR", m =>
        {
            string s = m.FetchString();
            int i = m.FetchInt();
            if (i < 1 || i > s.Length) throw new CaosRunError(0x20, "CHAR index out of range");
            return (sbyte)(byte)s[i - 1];
        });
        vm.Command("CHAR", m =>
        {
            var v = m.FetchVariable();
            int i = m.FetchInt(), c = m.FetchInt();
            if (v.Type != CaosType.String) throw new CaosRunError(0x12, "CHAR needs a string variable");
            string s = v.String;
            if (i < 1 || i > s.Length) throw new CaosRunError(0x20, "CHAR index out of range");
            if (c < 0 || c > 255) throw new CaosRunError(0x21, "CHAR value out of range");
            v.Set(string.Concat(s.AsSpan(0, i - 1), ((char)c).ToString(), s.AsSpan(i)));
        });
        // SINS @0046A720: std::string::find(search, start - 1) + 1, or -1 (start past the end, or not found)
        vm.Int("SINS", m =>
        {
            string s = m.FetchString();
            uint from = (uint)(m.FetchInt() - 1);
            string find = m.FetchString();
            if (from > (uint)s.Length) return -1;
            int i = s.IndexOf(find, (int)from, StringComparison.Ordinal);
            return i < 0 ? -1 : i + 1;
        });
        // READ @00464C60: the offset-th string after the TAG or ARRAY line, from the world's catalogue
        vm.String("READ", m =>
        {
            string tag = m.FetchString();
            int i = m.FetchInt();
            var cat = m.World.Catalogue ?? throw new CaosRunError(CaosRunError.Unsupported, "READ without a catalogue");
            return cat.TryGetValue(tag, out var list) ? (i >= 0 && i < list.Count ? list[i] : throw NoIndex(i, list.Count, tag))
                : throw CaosRunError.Handle($"Catalogue Error: CLE0016: Couldn't find Tag \"{tag}\"");
        });
        // WILD @00464F90: family genus species tag index. WildSearch @0053CDE0 tries the catalogue keys "tag f g s", "tag f g 0",
        // "tag f 0 0"; none: "tag 0 0 0" (a missing tag is CLE0016). Then string number index of that tag (CLE0012 out of range).
        vm.String("WILD", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            string tag = m.FetchString();
            int i = m.FetchInt();
            var cat = m.World.Catalogue ?? throw new CaosRunError(CaosRunError.Unsupported, "WILD without a catalogue");
            string key = $"{tag} {f} {g} {s}";
            if (!cat.ContainsKey(key)) key = $"{tag} {f} {g} 0";
            if (!cat.ContainsKey(key)) key = $"{tag} {f} 0 0";
            if (!cat.ContainsKey(key)) key = $"{tag} 0 0 0";
            return cat.TryGetValue(key, out var list)
                ? (i >= 0 && i < list.Count ? list[i] : throw NoIndex(i, list.Count, key))
                : throw CaosRunError.Handle($"Catalogue Error: CLE0016: Couldn't find Tag \"{key}\"");
        });
        // Catalogue::Err, not a run error: the exception's own text
        static CaosRunError NoIndex(int i, int count, string tag) =>
            CaosRunError.Handle($"Catalogue Error: CLE0012: Index {i} out of range 0 to {count - 1} for tag {tag}");
        vm.String("CAOS", StringRvCaos);
        // REAQ @00464EE0: 1 when the catalogue has the tag (map find), else 0
        vm.Int("REAQ", m =>
        {
            string tag = m.FetchString();
            var cat = m.World.Catalogue ?? throw new CaosRunError(CaosRunError.Unsupported, "REAQ without a catalogue");
            return cat.ContainsKey(tag) ? 1 : 0;
        });
        // REAN @00464E10: the number of strings under the tag; a missing tag is CLE0015
        vm.Int("REAN", m =>
        {
            string tag = m.FetchString();
            var cat = m.World.Catalogue ?? throw new CaosRunError(CaosRunError.Unsupported, "REAN without a catalogue");
            return cat.TryGetValue(tag, out var list) ? list.Count
                : throw CaosRunError.Handle($"Catalogue Error: CLE0015: Couldn't find Tag \"{tag}\"");
        });
        // FRSH @004627B0: MainCamera vtable +0x4C, a redraw: display only
        vm.Command("FRSH", _ => { });
        // LOWA @0046A8C0 → LowerCase @005439E0: C-locale tolower per byte (no setlocale in the engine): ASCII only
        vm.String("LOWA", m => AsciiCase(m.FetchString(), false));
        vm.String("UPPA", m => AsciiCase(m.FetchString(), true));
        vm.Int("STOI", m => Atoi(m.FetchString()));
        vm.Float("STOF", m => Atof(m.FetchString()));
    }

    /// <summary>C atoi: leading spaces, a sign, then digits up to the first non-digit (live: " 12abc" = 12).</summary>
    static int Atoi(string s)
    {
        int p = 0;
        while (p < s.Length && char.IsWhiteSpace(s[p])) p++;
        bool neg = p < s.Length && s[p] == '-';
        if (p < s.Length && s[p] is '-' or '+') p++;
        int v = 0;
        while (p < s.Length && char.IsAsciiDigit(s[p])) v = unchecked(v * 10 + (s[p++] - '0'));
        return neg ? -v : v;
    }

    /// <summary>C atof: the longest numeric prefix.</summary>
    static float Atof(string s)
    {
        s = s.TrimStart();
        for (int n = s.Length; n > 0; n--)
            if (double.TryParse(s[..n], NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return (float)d;
        return 0;
    }
}
