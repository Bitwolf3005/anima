namespace Anima.C2E.Physics;

/// <summary>The outcome of one <see cref="IPhysics.MoveAgentInRect"/> tick: a hit (event 6, WALL, the velocity at the hit)
/// and a stop (+0xC10 = 1).</summary>
public struct AgentRectMove
{
    public bool Hit, Stop;
    public int Wall;
    public (double X, double Y) Vc;
}
