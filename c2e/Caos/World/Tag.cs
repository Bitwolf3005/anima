using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>Operand type tags (CAOSMachine::FetchGenericRV).</summary>
public static class Tag
{
    public const int Int = 0, Float = 1, String = 2, Var = 3, IntRV = 4, StringRV = 5, AgentRV = 6, FloatRV = 7;

    /// <summary>The syntax table an r-value tag looks its id up in.</summary>
    public static int Table(int tag) => tag switch
    {
        Var => CaosSyntax.Variables, IntRV => CaosSyntax.IntRV, StringRV => CaosSyntax.StringRV,
        AgentRV => CaosSyntax.AgentRV, FloatRV => CaosSyntax.FloatRV,
        _ => throw new ArgumentOutOfRangeException(nameof(tag)),
    };
}
