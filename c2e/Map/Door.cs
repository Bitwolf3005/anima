namespace Anima.C2E.Map;

/// <summary>A DS Door (Door::Door @00518070): a wall, floor or ceiling line between two rooms, or a room's outer side.
/// One object serves the room system (the rooms' door lists, <see cref="Room.Doors"/>) and, when it joins two rooms,
/// the CA update (<see cref="C2EWorld.CaDoors"/>). An agent passes it only when the door's permeability is at least
/// the agent's.</summary>
public sealed class Door : CaDoor
{
    /// <summary>Door +4: 1 for a floor or ceiling, 0 for a wall; +0xc: how many rooms it joins.</summary>
    public int Horizontal, Count;
    /// <summary>The engine's floats: Door +18 start, +20 end, +28 end - start, +34/+3c the box (x from start and end as
    /// given, y min and max). <see cref="S"/>, <see cref="E"/>, <see cref="D"/> and <see cref="X0"/>.. read them as doubles.</summary>
    public float Sx, Sy, Ex, Ey, Dx, Dy, BoxX0, BoxY0, BoxX1, BoxY1;
    public (double X, double Y) S => (Sx, Sy);
    public (double X, double Y) E => (Ex, Ey);
    public (double X, double Y) D => (Dx, Dy);
    public double X0 => BoxX0;
    public double Y0 => BoxY0;
    public double X1 => BoxX1;
    public double Y1 => BoxY1;

    public Door(int horizontal, int perm, int count, int a, int b, float sx, float sy, float ex, float ey)
    { Horizontal = horizontal; Perm = perm; Count = count; RoomA = a; RoomB = b; Set(sx, sy, ex, ey); }

    /// <summary>Door::Door's tail: vector, length and box (x from start and end as given, y min/max).</summary>
    public void Set(float sx, float sy, float ex, float ey)
    {
        Sx = sx; Sy = sy; Ex = ex; Ey = ey;
        Dx = ex - sx; Dy = ey - sy;
        Length = (float)Math.Sqrt((double)Dx * Dx + (double)Dy * Dy);
        BoxX0 = sx; BoxX1 = ex;
        if (ey <= sy) { BoxY0 = ey; BoxY1 = sy; } else { BoxY0 = sy; BoxY1 = ey; }
    }
}
