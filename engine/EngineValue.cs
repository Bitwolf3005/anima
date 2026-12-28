namespace Anima.Engine;

/// <summary>A message parameter or setting as the engine sees it (DS's CAOSVar: an int, a float, a string or an
/// agent). An agent value holds null for NULL or a dead agent.</summary>
public readonly struct EngineValue
{
    public readonly ValueKind Kind;
    public readonly int Int;
    public readonly float Float;
    public readonly string String;
    public readonly IAgent? Agent;

    EngineValue(ValueKind k, int i, float f, string s, IAgent? a) { Kind = k; Int = i; Float = f; String = s; Agent = a; }
    public static EngineValue Of(int v) => new(ValueKind.Int, v, 0, "", null);
    public static EngineValue Of(float v) => new(ValueKind.Float, 0, v, "", null);
    public static EngineValue Of(string v) => new(ValueKind.String, 0, 0, v, null);
    public static EngineValue Of(IAgent? v) => new(ValueKind.Agent, 0, 0, "", v);
    public static readonly EngineValue Zero = Of(0);
}
