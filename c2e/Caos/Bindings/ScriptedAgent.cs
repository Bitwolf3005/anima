using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>
/// A terrarium agent as the CAOS VM sees it. Every agent a script touches gets one (FROM, ENUM, TARG);
/// only agents with <see cref="Agent.Scripted"/> set are driven by their scripts.
/// </summary>
public sealed class ScriptedAgent : ICaosScripted, IAgentScript
{
    public readonly Agent A;
    public ScriptedAgent(Agent a, CaosWorld world) { A = a; Scripts = new AgentScripts(world, this); }
    internal C2ECaos Host = null!;

    // the engine's view (IAgentScript)
    int IAgentScript.Execute(int ev, IAgent? from, EngineValue p1, EngineValue p2) =>
        Scripts.Execute(ev, from == null ? null : Host.Of(from.AsAgent()), Host.Var(p1), Host.Var(p2));
    int IAgentScript.ExecuteFor(int family, int genus, int species, int ev, IAgent? from, EngineValue p1, EngineValue p2) =>
        Scripts.ExecuteFor(family, genus, species, ev, from == null ? null : Host.Of(from.AsAgent()), Host.Var(p1), Host.Var(p2));
    void IAgentScript.Update() => Scripts.Update();
    bool IAgentScript.Running => Scripts.Running;
    void IAgentScript.StopAll() => Scripts.StopAll();
    int IAgentScript.RunningEvent => Scripts.Running && Scripts.Top.Script is { } s ? s.Event : -1;
    void IAgentScript.RunError(int code, string message) => Scripts.RunError(new CaosRunError(code, message));
    void IAgentScript.Kill()
    {
        for (int i = 0; i < OV.Length; i++) OV[i] = new CaosVar();
        Names.Clear();
        Scripts.StopAll();
    }

    public int Family => A.Family;
    public int Genus => A.Genus;
    public int Species => A.Species;
    public int Unid => (int)A.Id;
    public bool Alive => !A.Garbage;
    public bool Dying => A.Dying;
    public bool Paused => A.Paused;
    public void Freeze() => A.Paused = true;
    public void KillOnError()
    {
        if (A.Id == C2EWorld.HandId) return;
        A.Dying = true;
        Scripts.StopAll();
    }
    internal Action? PauseWorld, ShowOnCamera;
    public void PauseGame() => PauseWorld?.Invoke();
    public void MoveCameraHere() => ShowOnCamera?.Invoke();
    public bool IsCreature => A.Kind == Kind.Creature;
    /// <summary>TYPE @00457400: creature 7, vehicle 6 (a vehicle is also compound, so it is tested first), compound 5,
    /// the pointer 4, simple 3.</summary>
    public int AgentType => A.Kind switch
    {
        Kind.Creature => 7,
        Kind.Hand => 4,
        _ => A.Vehicle != null ? 6 : A.Script != null && !A.Simple ? 5 : 3,
    };
    public CaosVar[] OV { get; } = Enumerable.Range(0, 100).Select(_ => new CaosVar()).ToArray();
    public AgentScripts Scripts { get; }
    public int Bhvr => A.Bhvr;
    /// <summary>For a creature: its attention (GetItAgent), read when a script starts (_IT_).</summary>
    public Func<ICaosAgent?>? ItSource;
    public ICaosAgent? ItAgent => ItSource?.Invoke();
    /// <summary>NAME variables.</summary>
    public readonly Dictionary<string, CaosVar> Names = new(StringComparer.Ordinal);
    /// <summary>A NAME/MAME key: DS keys the map by the whole CAOSVar (the agent's name map at +A78), so integer 166
    /// and string "166" differ (the Creature Care Kit uses `setv name 0 2`, `sets name 166 ...`). A string key is
    /// itself; an integer is "\u0001" + value, a float "\u0002" + value (SaveExport writes the same).</summary>
    public static string NameKey(CaosVar k) => k.Type switch
    {
        CaosType.String => k.String,
        CaosType.Int => "\u0001" + k.Int.ToString(System.Globalization.CultureInfo.InvariantCulture),
        CaosType.Float => "\u0002" + k.Float.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => throw new CaosRunError(CaosRunError.NotString, "NAME key is an agent"),
    };
    /// <summary>The inverse of <see cref="NameKey"/>.</summary>
    public static CaosVar KeyToVar(string k) =>
        k.Length > 0 && k[0] == '\u0001' ? CaosVar.Of(int.Parse(k.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture))
        : k.Length > 0 && k[0] == '\u0002' ? CaosVar.Of(float.Parse(k.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture))
        : CaosVar.Of(k);
    /// <summary>CAOSVar::operator&lt; @00503110: by type (int, float, string), then by value.</summary>
    public static readonly IComparer<CaosVar> KeyOrder = Comparer<CaosVar>.Create((a, b) =>
    {
        if (a.Type != b.Type) return a.Type.CompareTo(b.Type);
        return a.Type switch
        {
            CaosType.Int => a.Int.CompareTo(b.Int),
            CaosType.Float => a.Float.CompareTo(b.Float),
            _ => string.CompareOrdinal(a.String, b.String),
        };
    });
    /// <summary>CompoundAgent::AddPart @004A4D20 as the PAT: handlers use it (SubCommand_PAT_DULL @00459A50): an occupied
    /// slot refuses the part and the handler throws run error 0x76 with the part number. (A negative number would grow the
    /// engine's vector by ~4G entries; not modelled.) The engine's other effects on the new part are display only.</summary>
    public void AddPart(int part, ImagePart p) => A.AddPart(part, p);
    public ImagePart Part(int n) => A.Part(n);

    /// <summary>Loaded from a C2E save: the agent's fields the world doesn't simulate (JSON, SaveExport's "ds"), for
    /// <see cref="WorldSave.Agent"/> to write back. "" for an agent made here.</summary>
    public string SaveKept = "";

    /// <summary>What the world file doesn't hold: Scripted, the plane, OV, NAME, the parts and the scripts.</summary>
    public void Save(BinaryWriter o)
    {
        o.Write(A.Scripted); o.Write(A.Plane); o.Write(A.NormalPlane); o.Write(A.Range); o.Write(A.Simple);
        foreach (var v in OV) CaosState.Write(o, v);
        CaosState.Write(o, Names);
        o.Write(A.Parts.Count);
        foreach (var (n, p) in A.Parts) { o.Write(n); p.Save(o); }
        foreach (var d in new[] { A.PickupPoints, A.HandlePoints })
        {
            o.Write(d.Count);
            foreach (var (k, (x, y)) in d) { o.Write(k); o.Write(x); o.Write(y); }
        }
        o.Write(A.Vehicle != null); A.Vehicle?.Save(o);
        o.Write(A.FloatWith); o.Write(A.Clac); o.Write(A.PixelPerfect); o.Write(SaveKept);
        o.Write(A.ClickState); foreach (var c in A.ClickCycle) o.Write(c);
        Scripts.Save(o);
    }

    public void Load(BinaryReader i, Func<int, ICaosAgent?> find)
    {
        A.Scripted = i.ReadBoolean(); A.Plane = i.ReadInt32(); A.NormalPlane = i.ReadInt32(); A.Range = i.ReadSingle(); A.Simple = i.ReadBoolean();
        foreach (var v in OV) CaosState.Read(i, v, find);
        CaosState.Read(i, Names, find);
        A.Parts.Clear();
        for (int n = i.ReadInt32(); n > 0; n--) { int k = i.ReadInt32(); A.Parts[k] = ImagePart.Load(i); }
        if (A.Parts.TryGetValue(0, out var p0)) A.Pose = p0.Pose;
        foreach (var d in new[] { A.PickupPoints, A.HandlePoints })
        {
            d.Clear();
            for (int n = i.ReadInt32(); n > 0; n--) { int k = i.ReadInt32(); d[k] = (i.ReadInt32(), i.ReadInt32()); }
        }
        A.Vehicle = i.ReadBoolean() ? Cabin.Load(i) : null;
        A.FloatWith = i.ReadInt64(); A.Clac = i.ReadInt32(); A.PixelPerfect = i.ReadBoolean(); SaveKept = i.ReadString();
        A.ClickState = i.ReadInt32(); for (int k = 0; k < 3; k++) A.ClickCycle[k] = i.ReadInt32();
        Scripts.Load(i, find);
    }
}
