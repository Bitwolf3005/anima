namespace Anima.Engine;

/// <summary>An engine error a script command caused (a bad metaroom, port index): the scripting layer reports it
/// as its own run error with this code.</summary>
public sealed class EngineError(int code, string message, params object[] args) : Exception(message)
{
    public int Code { get; } = code;
    public object[] Args { get; } = args;
    /// <summary>The codes the engine raises (CAOS's run error numbers).</summary>
    public const int InvalidTarget = 1001;
}
