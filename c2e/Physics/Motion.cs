namespace Anima.C2E.Physics;

/// <summary>An agent's movement factors as the engine stores them: ELAS/100, 1 - AERO/100, 1 - FRIC/100 and ACCG
/// (see <see cref="PhysBody.Set"/>).</summary>
public readonly record struct Motion(double Elas, double Aero, double Fric, double Gravity);
