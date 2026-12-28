using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>A run error (CAOSMachine::ThrowRunError): the script stops. Code = the engine's error number.</summary>
/// <param name="args">What fills the catalogue message's %d, %f and %s, in order.</param>
public sealed class CaosRunError(int code, string message, params object[] args) : Exception(message)
{
    public int Code { get; } = code;
    /// <summary>Our own wording, for diagnostics; <see cref="Exception.Message"/> is DS's once localised.</summary>
    public string Detail { get; private init; } = message;
    bool localised;

    /// <summary>ThrowRunError's text: CAOS.catalogue "caos" line <see cref="Code"/> put through vsprintf. The error
    /// itself without a catalogue, or for a number that is not the engine's.</summary>
    public CaosRunError Localise(Dictionary<string, List<string>>? catalogue)
    {
        if (localised || catalogue?.GetValueOrDefault("caos") is not { } lines || Code < 0 || Code >= lines.Count) return this;
        int next = 0;
        string text = System.Text.RegularExpressions.Regex.Replace(lines[Code], "%[dfs]", m =>
            next >= args.Length ? m.Value
            : m.Value == "%f" ? Convert.ToSingle(args[next++], CultureInfo.InvariantCulture).ToString("F6", CultureInfo.InvariantCulture)
            : Convert.ToString(args[next++], CultureInfo.InvariantCulture)!);
        return new CaosRunError(Code, text) { Detail = Detail, localised = true };
    }

    /// <summary>An AgentHandleException, thrown by the handle itself where the handler has no check: the engine's own
    /// text, not a catalogue line.</summary>
    public static CaosRunError Handle(string message) => new(BasicException, message);
    public static CaosRunError NullHandle() => Handle("AHE0001: Attempt to access NULL handle");

    public const int Blocking = 6, InvalidTarg = 7, InvalidAgentHandle = 8, NullAgentHandle = 9, DivideByZero = 0xC, ScriptLocked = 0xD, NotInteger = 0x10, NotString = 0x12, NotAgent = 0x13,
                     BadComparison = 0x1B, NotNumeric = 0x1C, BadValueTag = 0x1D, BadRepeat = 0x51, Frozen = 0x65;
    // Not engine numbers: errors of this VM (unknown opcode, invalid target, empty stack).
    public const int Unsupported = 1000, InvalidTarget = 1001, StackEmpty = 1002, BasicException = 1003,
                     TagError = 1004;   // ThrowTagRunError(tag, n): a catalogue-text error (NET: EXPO/MAKE "net_babel" 2)
}
