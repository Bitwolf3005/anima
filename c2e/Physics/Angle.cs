namespace Anima.C2E.Physics;

/// <summary>
/// The engine's <c>Angle</c> (Circle.obj / Angle.obj, 12 bytes): a radian value in [0, 2π) plus the unit
/// vector it points along. Used only by the rotation physics (<see cref="Presence"/>, ATTR 1024/2048),
/// which neither the DS nor the C3 bootstraps reach, but hand-typed CAOS can.
///
/// Floating point as the engine does it (x87, 53-bit): intermediates are doubles, stored fields are
/// floats, and the constants 2π and π/2 are the 32-bit floats <c>0x40C90FDB</c> and <c>0x3FC90FDB</c>
/// (the "__real@4@4001c90fdb…" / "3fffc90fdb…" literals), not the exact values.
/// </summary>
public struct Angle
{
    public const float TwoPi = 6.2831855f;      // 0x40C90FDB
    public const float HalfPi = 1.5707964f;     // 0x3FC90FDB

    /// <summary>Offset 0: the angle in radians, 0 = pointing up, growing clockwise (0 .. 2π).</summary>
    public float Radians;
    /// <summary>Offset 4: the unit vector's x (cos of the engine angle).</summary>
    public float VecX;
    /// <summary>Offset 8: the unit vector's y (y down).</summary>
    public float VecY;

    /// <summary>Angle::BoundRadians @005803D0: while v >= 2π subtract; while v &lt; 0 add. The loops run on the
    /// x87 stack (no rounding to float between steps) and the result is returned unrounded. A NaN
    /// passes the first loop and then spins in the second one forever; that is a hang in the engine and
    /// throws here.</summary>
    public static double BoundRadians(double v)
    {
        while (v >= (double)TwoPi) v -= (double)TwoPi;
        if (double.IsNaN(v)) throw new System.InvalidOperationException("Angle::BoundRadians: NaN (the engine loops forever)");
        while (v < 0.0) v += (double)TwoPi;
        return v;
    }

    /// <summary>Angle::ConvertAngleToVectorInRadians @00580420: (cos(-(a - π/2)), -sin(-(a - π/2))), each
    /// stored as a float. The argument is a float parameter; the subtraction and trig are 53-bit.</summary>
    public static (float X, float Y) ConvertAngleToVectorInRadians(float a)
    {
        double t = -((double)a - (double)HalfPi);
        double c = System.Math.Cos(t);
        double s = System.Math.Sin(t);
        return ((float)c, (float)-s);
    }

    /// <summary>Angle::SetInRadians @00580350. Note the engine bounds the float into [0, 2π) for the stored
    /// angle but computes the vector from the UNBOUNDED argument (cos from the unrounded t, sin from the
    /// float-stored t).</summary>
    public void SetInRadians(float a)
    {
        Radians = (float)BoundRadians(a);
        // FST [EBP+8] after the negate: FCOS takes the unrounded t, FSIN the float-stored t (005803A9..B1).
        double t = -((double)a - (double)HalfPi);
        VecX = (float)System.Math.Cos(t);
        VecY = (float)-System.Math.Sin((double)(float)t);
    }

    /// <summary>Angle::SetVector @00580140. A zero vector gives (0,0); otherwise it is normalised
    /// (sqrt(1 / (x*x + y*y)) in 53-bit, products stored as floats). A NaN x (checked twice on x, never y,
    /// as in the engine) resets the vector to (0, -1). The angle is ±acos(x) (sign from y > 0) mapped by
    /// π/2 - that, then bounded.</summary>
    public void SetVector(float x, float y)
    {
        float nx, ny;
        // FCOMP + TEST AH,0x40 (C3): "equal" is also true for an unordered NaN.
        if ((x == 0f || float.IsNaN(x)) && (y == 0f || float.IsNaN(y))) { nx = 0f; ny = 0f; }
        else
        {
            double k = System.Math.Sqrt(1.0 / ((double)y * y + (double)x * x));
            nx = (float)(k * x);
            ny = (float)(k * y);
        }
        VecX = nx; VecY = ny;
        if (float.IsNaN(VecX)) { VecX = 0f; VecY = -1f; }
        double ac = System.Math.Acos(VecX);
        if (VecY > 0f) ac = -ac;
        double v = -ac + (double)HalfPi;
        Radians = (float)BoundRadians(v);
    }
    /// <summary>Angle::Write @005800D0: the radians float, then the vector (two floats).</summary>
    public readonly void Write(System.IO.BinaryWriter o) { o.Write(Radians); o.Write(VecX); o.Write(VecY); }

    /// <summary>Angle::Read @00580100: only when the archive version is above 0x15 (else returns false, reads
    /// nothing). Raw values, no bounding.</summary>
    public bool Read(System.IO.BinaryReader r, int fileVersion)
    {
        if (fileVersion <= 0x15) return false;
        Radians = r.ReadSingle(); VecX = r.ReadSingle(); VecY = r.ReadSingle();
        return true;
    }
}
