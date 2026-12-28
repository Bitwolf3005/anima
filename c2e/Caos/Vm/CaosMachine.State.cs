namespace Anima.C2E.Caos;

public sealed partial class CaosMachine
{
    /// <summary>The machine between ticks: script, ip, state (a blocked command re-runs its opcode), the
    /// counters and ENUM lists, INST/LOCK, TARG/OWNR/FROM/_IT_/_P1_/_P2_, PART and VA00-VA99.</summary>
    public void Save(BinaryWriter o)
    {
        o.Write((byte)State);
        if (State == RunState.Stopped) return;
        CaosState.Write(o, Script!);
        o.Write(Ip); o.Write(OpIp); o.Write(Opcode);
        o.Write(Ints.Count); foreach (int n in Ints) o.Write(n);
        o.Write(Handles.Count); foreach (var h in Handles) CaosState.Write(o, h);
        o.Write(Inst); o.Write(Lock);
        CaosState.Write(o, targ); CaosState.Write(o, owner); CaosState.Write(o, It);
        CaosState.Write(o, From); CaosState.Write(o, P1); CaosState.Write(o, P2);
        o.Write(Part);
        CaosState.Write(o, CamAgent); o.Write(CamPart);
        foreach (var v in VA) CaosState.Write(o, v);
    }

    /// <summary>A C2E save's machine (CAOSMachine::Write @004C9150): +14 ip, +18 instruction start, +1C state,
    /// +5C LOCK, +84 PART, the int stack and the ENUM list. A blocked machine re-runs <paramref name="opcode"/> (the
    /// save names the blocking command). INST (+54) isn't saved: it is off.</summary>
    public void Restore(MacroScript script, RunState state, int ip, int opIp, int opcode, IEnumerable<int> ints,
                        IEnumerable<ICaosAgent?> handles, bool locked, ICaosAgent? targ, ICaosAgent? ownr, ICaosAgent? it,
                        CaosVar from, CaosVar p1, CaosVar p2, int part, IReadOnlyDictionary<int, CaosVar> va)
    {
        Stop();
        if (state == RunState.Stopped) return;
        Script = script; code = script.Code; State = state;
        script.LockCount++;                         // MacroScript::Read restores the count: one per machine in it
        Ip = ip; OpIp = opIp; Opcode = opcode;
        Ints.AddRange(ints); Handles.AddRange(handles);
        Lock = locked;
        this.targ = targ; owner = ownr; It = it;
        From.Set(from); P1.Set(p1); P2.Set(p2);
        Part = part;
        foreach (var (k, v) in va) VA[k].Set(v);
    }

    public void Load(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        Stop();
        var state = (RunState)i.ReadByte();
        if (state == RunState.Stopped) return;
        Script = CaosState.ReadScript(i);
        code = Script.Code;
        State = state;
        Ip = i.ReadInt32(); OpIp = i.ReadInt32(); Opcode = i.ReadInt32();
        for (int n = i.ReadInt32(); n > 0; n--) Ints.Add(i.ReadInt32());
        for (int n = i.ReadInt32(); n > 0; n--) Handles.Add(CaosState.ReadAgent(i, find));
        Inst = i.ReadBoolean(); Lock = i.ReadBoolean();
        targ = CaosState.ReadAgent(i, find); owner = CaosState.ReadAgent(i, find); It = CaosState.ReadAgent(i, find);
        CaosState.Read(i, From, find); CaosState.Read(i, P1, find); CaosState.Read(i, P2, find);
        Part = i.ReadInt32();
        CamAgent = CaosState.ReadAgent(i, find); CamPart = i.ReadInt32();
        foreach (var v in VA) CaosState.Read(i, v, find);
    }
}
