namespace Anima.C2E.Physics;

/// <summary>A rectangle by its sides (a vehicle's cabin in world coordinates).</summary>
public readonly record struct Bounds(double Left, double Right, double Top, double Bottom);
