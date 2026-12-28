namespace Anima.C2E.Physics;

/// <summary>A collision message (event 6): the velocity at the hit and the wall (0 left, 1 right,
/// 2 ceiling, 3 floor).</summary>
public readonly record struct PhysHit(double Vx, double Vy, int Wall);
