namespace Anima.C2E.Caos;

/// <summary>
/// Saving the VM with the host's world: the scriptorium, game variables, world tick and
/// message queue (<see cref="CaosWorld.Save"/>), and per agent its timer and stack of machines
/// (<see cref="AgentScripts.Save"/>). Agents are written as their UNID (-1 for NULL or dead); the host
/// loads its agents first and resolves them with <c>find</c>. A dead agent loads as NULL, which is how a
/// handle to it reads anyway. Scripts are written whole (bytecode and source), so a running script that
/// has since been replaced in the scriptorium goes on as it was.
/// </summary>
public static class CaosState
{
    public static void Write(BinaryWriter o, ICaosAgent? a) => o.Write(a is { Alive: true } ? a.Unid : -1);

    public static ICaosAgent? ReadAgent(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        int id = i.ReadInt32();
        return id < 0 ? null : find(id);
    }

    public static void Write(BinaryWriter o, CaosVar v)
    {
        o.Write((byte)v.Type);
        switch (v.Type)
        {
            case CaosType.Int: o.Write(v.Int); break;
            case CaosType.Float: o.Write(v.Float); break;
            case CaosType.String: o.Write(v.String); break;
            default: Write(o, v.Agent); break;
        }
    }

    public static void Read(BinaryReader i, CaosVar v, Func<int, ICaosAgent?> find)
    {
        switch ((CaosType)i.ReadByte())
        {
            case CaosType.Int: v.Set(i.ReadInt32()); break;
            case CaosType.Float: v.Set(i.ReadSingle()); break;
            case CaosType.String: v.Set(i.ReadString()); break;
            default: v.Set(ReadAgent(i, find)); break;
        }
    }

    public static CaosVar ReadVar(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        var v = new CaosVar();
        Read(i, v, find);
        return v;
    }

    public static void Write(BinaryWriter o, MacroScript s)
    {
        o.Write(s.Family); o.Write(s.Genus); o.Write(s.Species); o.Write(s.Event);
        o.Write(s.Code.Length); o.Write(s.Code); o.Write(s.Source);
        o.Write(s.AddressMap.Count);
        foreach (var (at, src) in s.AddressMap) { o.Write(at); o.Write(src); }
    }

    public static MacroScript ReadScript(BinaryReader i)
    {
        int f = i.ReadInt32(), g = i.ReadInt32(), s = i.ReadInt32(), e = i.ReadInt32();
        byte[] code = i.ReadBytes(i.ReadInt32());
        var script = new MacroScript(f, g, s, e, code, i.ReadString());
        var map = new (int, int)[i.ReadInt32()];
        for (int n = 0; n < map.Length; n++) map[n] = (i.ReadInt32(), i.ReadInt32());
        script.AddressMap = map;
        return script;
    }

    /// <summary>Named variables (GAME, NAME): count, then name and value each.</summary>
    public static void Write(BinaryWriter o, IReadOnlyDictionary<string, CaosVar> vars)
    {
        o.Write(vars.Count);
        foreach (var (k, v) in vars) { o.Write(k); Write(o, v); }
    }

    public static void Read(BinaryReader i, IDictionary<string, CaosVar> vars, Func<int, ICaosAgent?> find)
    {
        vars.Clear();
        for (int n = i.ReadInt32(); n > 0; n--) { string k = i.ReadString(); vars[k] = ReadVar(i, find); }
    }
}
