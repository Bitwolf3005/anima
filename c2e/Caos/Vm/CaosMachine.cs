using System.Text;

namespace Anima.C2E.Caos;

/// <summary>
/// One CAOS virtual machine (CAOSMachine, 0x884 bytes). It runs the engine's own
/// bytecode, so the quanta (one per opcode, the compiler's hidden GOTOs included) come out as in the
/// engine. An agent owns a stack of these; injected and install scripts get one of their own.
/// </summary>
public sealed partial class CaosMachine(CaosWorld world)
{
    public enum RunState { Stopped = 0, Running = 1, Blocked = 2 }

    public CaosWorld World { get; } = world;
    public CaosVm Vm => World.Vm;
    public ICaosHost Host => World.Host;

    public MacroScript? Script { get; private set; }
    byte[] code = [];
    public int Ip;                     // +0x14
    public int OpIp { get; private set; }   // +0x18: ip of the current instruction
    public RunState State { get; private set; }
    public int Opcode { get; private set; }

    public readonly List<int> Ints = [];             // +0x24: WAIT counters, REPS, LOOP, GSUB, ENUM
    public readonly List<ICaosAgent?> Handles = [];  // +0x34: ENUM family agent lists
    public bool Inst;                                // +0x54
    int quanta;                                      // +0x58 (-1 = unlimited)
    public bool Lock;                                // +0x5C

    ICaosAgent? targ, owner;
    public CaosVar From = CaosVar.Of((ICaosAgent?)null), P1 = new(), P2 = new();   // +0x6C, +0x88, +0x9C
    public ICaosAgent? It;                                  // +0x80
    public int Part;                                        // +0x84
    /// <summary>+0x60, SCAM's remote camera: DS holds the CameraPart's RemoteCamera pointer; ours the compound
    /// agent and part number, which the host resolves. Null = the main camera. Cleared by Stop, saved.</summary>
    public ICaosAgent? CamAgent;
    public int CamPart;
    public readonly CaosVar[] VA = Enumerable.Range(0, 100).Select(_ => new CaosVar()).ToArray();

    /// <summary>OUTV/OUTS/OUTX go here (the reply of an injected script); null discards.</summary>
    public StringBuilder? Output;
    /// <summary>The last run error, kept after the script stopped.</summary>
    public CaosRunError? Error { get; private set; }
    /// <summary>A run error leaves the script running, for the caller to decide (an agent's machines).</summary>
    public bool HoldOnError;

    /// <summary>TARG, or null when unset or dead.</summary>
    public ICaosAgent? Targ { get => targ is { Alive: true } ? targ : null; set => targ = value; }
    public ICaosAgent? Owner { get => owner is { Alive: true } ? owner : null; set => owner = value; }
    /// <summary>TARG for a command that needs one ("invalid targ" otherwise).</summary>
    public ICaosAgent Target => Targ ?? throw new CaosRunError(CaosRunError.InvalidTarg, "invalid TARG");
    public int QuantaLeft { get => quanta; set => quanta = value; }

    // ---- starting and stopping (StartScriptExecuting @004C74A0, StopScriptExecuting @004C7580)

    public void Start(MacroScript script, ICaosAgent? ownr = null, CaosVar? from = null,
                      CaosVar? p1 = null, CaosVar? p2 = null)
    {
        Stop();
        Script = script;
        script.LockCount++;                         // MacroScript::Lock @00504D60
        code = script.Code;
        Ip = 0;
        State = RunState.Running;
        owner = targ = ownr;
        It = ownr?.ItAgent;                         // a creature's owner: its attention now, not kept up to date
        if (from != null) From.Set(from);
        if (p1 != null) P1.Set(p1);
        if (p2 != null) P2.Set(p2);
    }

    public void Stop()
    {
        State = RunState.Stopped;
        FlushOutput();
        Input = null;
        Inst = Lock = false;
        Ints.Clear();
        Handles.Clear();
        targ = owner = It = null;
        From.Set((ICaosAgent?)null); P1.Clear(); P2.Clear();   // StopScriptExecuting: FROM is a null agent
        Part = 0;
        CamAgent = null; CamPart = 0;                // StopScriptExecuting @004C7580 clears +0x60
        foreach (var v in VA) v.Clear();
        if (Script != null) Script.LockCount--;     // MacroScript::Unlock @00504D70
        Script = null;
        code = [];
    }

    public void Block()
    {
        if (quanta == -1) throw new CaosRunError(CaosRunError.Blocking, "blocking command in a script that can't block");
        State = RunState.Blocked;
        Inst = false;
    }

    public void UnBlock() => State = RunState.Running;
    public bool IsBlocked => State == RunState.Blocked;

    /// <summary>
    /// UpdateVM @004C7790: run up to <paramref name="quantaLimit"/> instructions (-1 = to the end; blocking
    /// is then an error). INST spends none. A blocked command is re-dispatched first. Returns true if the
    /// script has stopped. A run error stops the script and is kept in <see cref="Error"/>.
    /// </summary>
    public bool Update(int quantaLimit)
    {
        if (owner is { Alive: false }) return true;
        if (State == RunState.Stopped) return true;
        quanta = quantaLimit;
        int count = 0;
        try
        {
            while (quanta == -1 || quanta > 0)
            {
                OpIp = Ip;
                if (State == RunState.Running) Opcode = ReadU16();
                Vm.Handler<Action<CaosMachine>>(this, CaosSyntax.Commands, Opcode)(this);
                if (quanta > 0 && !Inst) quanta--;
                if (State != RunState.Running) break;
                if (++count >= 1_000_000) throw new CaosRunError(CaosRunError.Frozen, "frozen script (1,000,000 instructions)");
            }
        }
        catch (Exception x) when ((x as CaosRunError ?? Vm.TranslateError?.Invoke(x)) is { } e)
        {
            Error = e.Localise(World.Catalogue);
            if (!HoldOnError) Stop();
        }
        return State == RunState.Stopped;
    }

    /// <summary>Compile and run CAOS to the end, as an injected script (quanta -1). Returns its output.</summary>
    public string Inject(string source, ICaosAgent? ownr = null)
    {
        Error = null;
        Start(new MacroScript(0, 0, 0, 0, Vm.Compiler.Compile(source), source), ownr);
        commandOffsets = Vm.Compiler.CommandOffsets;
        var sb = Output ??= new StringBuilder();
        int at = sb.Length;
        Update(-1);
        return sb.ToString(at, sb.Length - at);
    }

    Dictionary<int, int> commandOffsets = [];

    /// <summary>Source offset of the command that raised <see cref="Error"/> (the engine's error position), -1 if unknown.</summary>
    public int ErrorSourceOffset => commandOffsets.TryGetValue(OpIp, out int at) ? at : -1;

    public void ClearError() => Error = null;

    public string ErrorText => Error == null ? "" : $"run error {Error.Code}: {Error.Message.ReplaceLineEndings(" ")}";

    // ---- raw operand reads

    public int ReadU16() { int v = code[Ip] | code[Ip + 1] << 8; Ip += 2; return v; }
    public int ReadI32() { int v = BitConverter.ToInt32(code, Ip); Ip += 4; return v; }
    float ReadF32() { float v = BitConverter.ToSingle(code, Ip); Ip += 4; return v; }

    string ReadLiteral()
    {
        int end = Array.IndexOf(code, (byte)0, Ip);
        string s = CaosSyntax.Latin1.GetString(code, Ip, end - Ip);
        int n = end - Ip + 1;
        Ip += (n & 1) != 0 ? n + 1 : n;
        return s;
    }

    /// <summary>'b' operand: int32 count, the bytes, a pad byte when odd.</summary>
    public byte[] FetchBytes()
    {
        int n = ReadI32();
        var b = code.AsSpan(Ip, n).ToArray();
        Ip += n + (n & 1);
        return b;
    }

    // ---- typed fetches (FetchNumericRV @004C8B50 and friends)

    public CaosVar FetchVariable() => Vm.Handler<Func<CaosMachine, CaosVar>>(this, CaosSyntax.Variables, ReadU16())(this);

    /// <summary>A numeric operand; true when it is an integer (then <paramref name="i"/>), else <paramref name="f"/>.</summary>
    public bool FetchNumeric(out int i, out float f)
    {
        i = 0; f = 0;
        switch (ReadU16())
        {
            case Tag.Int: i = ReadI32(); return true;
            case Tag.Float: f = ReadF32(); return false;
            case Tag.Var:
                var v = FetchVariable();
                if (v.Type == CaosType.Int) { i = v.Int; return true; }
                if (v.Type == CaosType.Float) { f = v.Float; return false; }
                break;
            case Tag.IntRV: i = Vm.Handler<Func<CaosMachine, int>>(this, CaosSyntax.IntRV, ReadU16())(this); return true;
            case Tag.FloatRV: f = Vm.Handler<Func<CaosMachine, float>>(this, CaosSyntax.FloatRV, ReadU16())(this); return false;
        }
        throw new CaosRunError(CaosRunError.NotNumeric, "expected a number");
    }

    public int FetchInt() => FetchNumeric(out int i, out float f) ? i : CaosFormat.RoundToInt(f);
    public float FetchFloat() => FetchNumeric(out int i, out float f) ? i : f;

    public string FetchString()
    {
        switch (ReadU16())
        {
            case Tag.String: return ReadLiteral();
            case Tag.Var:
                var v = FetchVariable();
                if (v.Type != CaosType.String) throw new CaosRunError(CaosRunError.NotString, "expected a string");
                return v.String;
            case Tag.StringRV: return Vm.Handler<Func<CaosMachine, string>>(this, CaosSyntax.StringRV, ReadU16())(this);
        }
        throw new CaosRunError(CaosRunError.NotString, "expected a string");
    }

    public ICaosAgent? FetchAgent()
    {
        switch (ReadU16())
        {
            case Tag.Var:
                var v = FetchVariable();
                if (v.Type != CaosType.Agent) throw new CaosRunError(CaosRunError.NotAgent, "expected an agent");
                return v.Agent;
            case Tag.AgentRV:
                var a = Vm.Handler<Func<CaosMachine, ICaosAgent?>>(this, CaosSyntax.AgentRV, ReadU16())(this);
                return a is { Alive: true } ? a : null;
        }
        throw new CaosRunError(CaosRunError.NotAgent, "expected an agent");
    }

    /// <summary>'m' operand (FetchGenericRV @004C8D00): any value, as a fresh variable.</summary>
    public CaosVar FetchGeneric()
    {
        int tag = Peek16();
        switch (tag)
        {
            case Tag.Int or Tag.Float or Tag.IntRV or Tag.FloatRV:
                return FetchNumeric(out int i, out float f) ? CaosVar.Of(i) : CaosVar.Of(f);
            case Tag.String or Tag.StringRV: return CaosVar.Of(FetchString());
            case Tag.AgentRV: return CaosVar.Of(FetchAgent());
            case Tag.Var: Ip += 2; return FetchVariable().Copy();
        }
        throw new CaosRunError(CaosRunError.BadValueTag, $"bad value tag {tag}");
    }

    int Peek16() => code[Ip] | code[Ip + 1] << 8;

    // ---- conditions (Evaluate @004C8690, EvaluateSingle @004C85F0): left to right, no precedence

    public bool Evaluate()
    {
        bool r = EvaluateSingle();
        for (int logic = ReadU16(); logic != 0; logic = ReadU16())
        {
            bool b = EvaluateSingle();
            r = logic switch { 1 => r && b, 2 => r || b, _ => false };
        }
        return r;
    }

    bool EvaluateSingle()
    {
        int tag = Peek16();
        int cmp;
        switch (tag)
        {
            case Tag.Int or Tag.IntRV or Tag.Float or Tag.FloatRV:
            {
                float l = FetchFloat();
                cmp = ReadU16();
                return FloatCompare(l, FetchFloat(), cmp);
            }
            case Tag.String or Tag.StringRV:
            {
                string l = FetchString();
                cmp = ReadU16();
                return StringCompare(l, FetchString(), cmp);
            }
            case Tag.AgentRV:
            {
                var l = FetchAgent();
                cmp = ReadU16();
                return AgentCompare(l, FetchAgent(), cmp);
            }
        }
        // EvalVarSingle @004C8350: the variable's own type picks the comparison.
        Ip += 2;
        var v = FetchVariable();
        cmp = ReadU16();
        return v.Type switch
        {
            CaosType.Int => FloatCompare(v.Int, FetchFloat(), cmp),
            CaosType.Float => FloatCompare(v.Float, FetchFloat(), cmp),
            CaosType.String => StringCompare(v.String, FetchString(), cmp),
            _ => AgentCompare(v.Agent, FetchAgent(), cmp),
        };
    }

    // FloatCompare @004C7FA0 (ints arrive as float), StringCompare @004C8050 (unsigned bytes = Latin-1 ordinal),
    // AgentCompare @004C8110 (EQ/NE only, else run error 0x1B). EvalAgentRVSingle @004C81B0, EvalStringRVSingle @004C8250.
    static bool FloatCompare(float a, float b, int cmp) => cmp switch
    {
        1 => a == b, 2 => a != b, 3 => a > b, 4 => a < b, 5 => a >= b, 6 => a <= b, _ => false,
    };

    static bool StringCompare(string a, string b, int cmp)
    {
        int c = string.CompareOrdinal(a, b);
        return cmp switch { 1 => c == 0, 2 => c != 0, 3 => c > 0, 4 => c < 0, 5 => c >= 0, 6 => c <= 0, _ => false };
    }

    static bool AgentCompare(ICaosAgent? a, ICaosAgent? b, int cmp) => cmp switch
    {
        1 => ReferenceEquals(a, b), 2 => !ReferenceEquals(a, b),
        _ => throw new CaosRunError(CaosRunError.BadComparison, "agents compare only with EQ/NE"),
    };

    // ---- the integer stack

    public void Push(int v) => Ints.Add(v);
    public int Pop()
    {
        if (Ints.Count == 0) throw new CaosRunError(CaosRunError.StackEmpty, "VM stack empty");
        int v = Ints[^1];
        Ints.RemoveAt(Ints.Count - 1);
        return v;
    }
}
