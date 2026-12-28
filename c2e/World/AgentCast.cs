using System.Diagnostics.CodeAnalysis;

namespace Anima.C2E.World;

/// <summary>The C2E side gets its own <see cref="Agent"/> back from the seams' <see cref="IAgent"/>.
/// Every agent in a C2E world is an <see cref="Agent"/>, so the cast only fails for a foreign agent.</summary>
public static class AgentCast
{
    [return: NotNullIfNotNull(nameof(a))]
    public static Agent? AsAgent(this IAgent? a) => (Agent?)a;
}
