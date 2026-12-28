namespace Anima.Engine;

/// <summary>Anything in a world, as the seams see it: an id and a classifier.</summary>
public interface IAgent
{
    /// <summary>The agent's unique id (CAOS UNID).</summary>
    long Id { get; }
    int Family { get; }
    int Genus { get; }
    int Species { get; }
}
