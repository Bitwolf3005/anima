namespace Anima.C2E.Physics;

/// <summary>The world's movement and collision model: every place the world moves an agent or a creature,
/// or asks how far an obstacle is (OBST), goes through this. <see cref="ClassicPhysics"/> is DS's own
/// (<see cref="PhysicsCore"/>, matched bit for bit against live traces); a lab world swaps in another through
/// <see cref="C2EWorld.PhysicsModel"/>. The arguments and results are the small types below, so a model needs nothing
/// from the DS one but the room geometry (<see cref="WorldMap"/>, <see cref="PhysBody"/>), which is shared.</summary>
public interface IPhysics
{
    /// <summary>One tick of a free agent in the room system (Map::MoveAgentInsideRoomSystem); collisions go into
    /// <paramref name="events"/> when it is not null.</summary>
    void Move(WorldMap map, PhysBody a, List<PhysHit>? events);

    /// <summary>One tick of a creature in the room system: <paramref name="pos"/> is the down foot, <paramref name="v"/>
    /// the velocity; ATTR and PERM as CAOS has them.</summary>
    CreatureMove MoveCreature(WorldMap map, CreatureShape body, ref (double X, double Y) pos, ref (double X, double Y) v,
                              int attr, int perm, Motion m);

    /// <summary>One tick of an agent inside a vehicle's cabin: <paramref name="pos"/> is the top left of a box of
    /// <paramref name="size"/>; <paramref name="physics"/> is ATTR 128.</summary>
    AgentRectMove MoveAgentInRect(ref (double X, double Y) pos, ref (double X, double Y) v, (double W, double H) size,
                                  bool physics, Motion m, Bounds cabin);

    /// <summary>One tick of a creature inside a vehicle's cabin.</summary>
    CreatureMove MoveCreatureInRect(CreatureShape body, ref (double X, double Y) pos, ref (double X, double Y) v,
                                    bool physics, Motion m, Bounds cabin);

    /// <summary>OBST: distance to the nearest obstacle in direction <paramref name="dir"/> (0-3), or
    /// <see cref="PhysicsCore.FltMax"/> for none within <paramref name="range"/>. Agent box in the room system.</summary>
    double ObstacleDistance(WorldMap map, Box box, int dir, double range, int perm);

    /// <summary>OBST for a creature in the room system.</summary>
    double CreatureObstacleDistance(WorldMap map, CreatureShape body, int dir, double range, int perm);

    /// <summary>OBST for an agent in a vehicle's cabin.</summary>
    double ObstacleDistanceInRect(Box box, int dir, double range, Bounds cabin);

    /// <summary>OBST for a creature in a vehicle's cabin.</summary>
    double CreatureObstacleDistanceInRect(CreatureShape body, int dir, double range, Bounds cabin);
}
