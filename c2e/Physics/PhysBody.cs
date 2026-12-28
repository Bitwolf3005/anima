using System.Text.Json;

namespace Anima.C2E.Physics;

/// <summary>A moving agent as the engine's movement code sees it. Elas, Fric and Aero are the
/// engine's stored factors (see <see cref="Set"/>); X, Y is the top left corner.</summary>
public sealed class PhysBody
{
    public double X, Y, Vx, Vy;
    public double W, H;
    public int Perm = 50;
    /// <summary>elas/100, 1 - fric/100, 1 - aero/100, accg (all floats).</summary>
    public double Elas, Fric, Aero, Accg;
    /// <summary>CAOS ATTR: 128 suffer physics (gravity, drag, bounce), 64 suffer collisions.</summary>
    public int Attr = 192;
    /// <summary>At rest (CAOS FALL 0): the engine stops moving it until something pushes it.</summary>
    public bool Stopped;

    /// <summary>The CAOS ACCG, AERO, ELAS and FRIC values, stored as the engine stores them.</summary>
    public PhysBody Set(double accg, int aero, int elas, int fric)
    {
        Accg = PhysicsCore.F(accg);
        (Aero, Elas, Fric) = (PhysicsCore.LessPercent(aero), PhysicsCore.Percent(elas), PhysicsCore.LessPercent(fric));
        return this;
    }
}
