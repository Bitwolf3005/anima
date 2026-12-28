using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>
/// A CAOS variable (CAOSVar, 20 bytes: +4 stale byte, +8 type 0 int / 1 float / 2 string / 3 agent).
/// The stale byte is set on every VAnn when a script stops and makes the slot read as integer 0; the
/// C# VM resets the slots instead (the same thing, checked live in session 2).
/// </summary>
public sealed class CaosVar
{
    public CaosType Type { get; private set; }
    int i;
    float f;
    string s = "";
    ICaosAgent? a;
    /// <summary>A host's field behind the variable (VELX/VELY: the agent's velocity): told of every write. Not saved.</summary>
    public Action<CaosVar>? Written;

    public static CaosVar Of(int v) { var x = new CaosVar(); x.Set(v); return x; }
    public static CaosVar Of(float v) { var x = new CaosVar(); x.Set(v); return x; }
    public static CaosVar Of(string v) { var x = new CaosVar(); x.Set(v); return x; }
    public static CaosVar Of(ICaosAgent? v) { var x = new CaosVar(); x.Set(v); return x; }

    public void Set(int v) { Type = CaosType.Int; i = v; s = ""; a = null; Written?.Invoke(this); }
    public void Set(float v) { Type = CaosType.Float; f = v; s = ""; a = null; Written?.Invoke(this); }
    public void Set(string v) { Type = CaosType.String; s = v; a = null; Written?.Invoke(this); }
    public void Set(ICaosAgent? v) { Type = CaosType.Agent; a = v; s = ""; Written?.Invoke(this); }
    public void Set(CaosVar v)
    {
        Type = v.Type; i = v.i; f = v.f; s = v.s; a = v.a;
        Written?.Invoke(this);
    }
    public void Clear() => Set(0);
    public CaosVar Copy() { var x = new CaosVar(); x.Set(this); return x; }

    public int Int => Type == CaosType.Int ? i : throw new CaosRunError(CaosRunError.NotInteger, "Value is not an integer");
    public float Float => Type == CaosType.Float ? f : throw new CaosRunError(CaosRunError.NotNumeric, "not a float");
    public string String => Type == CaosType.String ? s : throw new CaosRunError(CaosRunError.NotString, "not a string");
    /// <summary>The agent, or null for NULL or a dead agent.</summary>
    public ICaosAgent? Agent => Type == CaosType.Agent
        ? (a is { Alive: true } ? a : null)
        : throw new CaosRunError(CaosRunError.NotAgent, "not an agent");

    public bool IsNumeric => Type is CaosType.Int or CaosType.Float;
    /// <summary>A numeric value as a float (int converted), as FetchFloatRV does.</summary>
    public float AsFloat => Type == CaosType.Int ? i : Float;

    public override string ToString() => Type switch
    {
        CaosType.Int => i.ToString(CultureInfo.InvariantCulture),
        CaosType.Float => CaosFormat.Float(f),
        CaosType.String => s,
        _ => a is { Alive: true } ? $"agent {a.Unid}" : "NULL",
    };
}
