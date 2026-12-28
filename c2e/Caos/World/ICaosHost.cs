namespace Anima.C2E.Caos;

/// <summary>What the machine needs from the world beyond single agents.</summary>
public interface ICaosHost
{
    /// <summary>Agents matching a classifier (0 = any), in the engine's FindByFGS order. NEXT walks it backwards.</summary>
    IEnumerable<ICaosAgent> FindByFgs(int family, int genus, int species);
    /// <summary>RAND a b, both ends included, either order.</summary>
    int Rand(int a, int b);
}
