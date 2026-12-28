namespace Anima.C2E.Physics;

/// <summary>DS's physics: unpacks the seam's arguments and forwards to <see cref="PhysicsCore"/>. Methods are virtual so a
/// lab model can replace one part (say, creature movement) and keep the rest.</summary>
public class ClassicPhysics : IPhysics
{
    public static readonly ClassicPhysics Instance = new();

    public virtual void Move(WorldMap map, PhysBody a, List<PhysHit>? events) => PhysicsCore.Move(map, a, events);

    public virtual CreatureMove MoveCreature(WorldMap map, CreatureShape s, ref (double X, double Y) pos,
        ref (double X, double Y) v, int attr, int perm, Motion m)
        => PhysicsCore.MoveCreature(map, ref pos, s.FootA, s.FootB, s.Top, ref v, attr, perm, m.Elas, m.Aero, m.Gravity);

    public virtual AgentRectMove MoveAgentInRect(ref (double X, double Y) pos, ref (double X, double Y) v,
        (double W, double H) size, bool physics, Motion m, Bounds c)
        => PhysicsCore.MoveAgentInRect(ref pos, ref v, size.W, size.H, physics, m.Elas, m.Aero, m.Fric, m.Gravity,
                                   c.Left, c.Right, c.Top, c.Bottom);

    public virtual CreatureMove MoveCreatureInRect(CreatureShape s, ref (double X, double Y) pos, ref (double X, double Y) v,
        bool physics, Motion m, Bounds c)
        => PhysicsCore.MoveCreatureInRect(ref pos, s.FootA, s.FootB, s.Top, ref v, physics, m.Elas, m.Aero, m.Gravity,
                                      c.Left, c.Right, c.Top, c.Bottom);

    public virtual double ObstacleDistance(WorldMap map, Box b, int dir, double range, int perm)
        => PhysicsCore.ObstacleDistance(map, b.X, b.Y, b.W, b.H, dir, range, perm);

    public virtual double CreatureObstacleDistance(WorldMap map, CreatureShape s, int dir, double range, int perm)
        => PhysicsCore.CreatureObstacleDistance(map, s.FootA, s.FootB, s.Top, dir, range, perm);

    public virtual double ObstacleDistanceInRect(Box b, int dir, double range, Bounds c)
        => PhysicsCore.ObstacleDistanceInRect(b.X, b.Y, b.W, b.H, dir, range, c.Left, c.Right, c.Top, c.Bottom);

    public virtual double CreatureObstacleDistanceInRect(CreatureShape s, int dir, double range, Bounds c)
        => PhysicsCore.CreatureObstacleDistanceInRect(s.FootA, s.FootB, s.Top, dir, range, c.Left, c.Right, c.Top, c.Bottom);
}
