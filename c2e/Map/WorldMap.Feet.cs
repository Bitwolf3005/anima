namespace Anima.C2E.Map;

/// <summary>
/// The engine's feet on the room system: SkeletalCreature::UpdateFeet @0042A1F0
/// → Map::TestNewUpFootInRoomSystem @00513E80. Floats as the engine keeps them: x87 sums in
/// double, rounded to float where the engine stores.
/// </summary>
public sealed partial class WorldMap
{
    const float Tenth = 0.1f;                  // __real@4@3ffbcccccd (005ACD3C)
    const float RoomEps = 1e-4f;               // __real@4@3ff1d1b717
    const double SnapReach = 50.0;             // DAT_005AE668
    const float RetryStep = 10f;               // DAT_005AE66C

    /// <summary>y of a floor or ceiling line at x: (x - sx) · (dy/dx) + sy, in x87 double.</summary>
    static double LineY(Door d, double x) => (x - (float)d.S.X) * ((double)(float)d.D.Y / (float)d.D.X) + (float)d.S.Y;

    static bool Covers(Door d, float x) => (float)d.S.X <= x && x <= (float)d.E.X;

    /// <summary>Map::IsPointBelowCeilingDoors @0050DE90: the first ceiling door over x decides.</summary>
    static bool BelowCeiling(Room r, float x, float y)
    {
        foreach (var d in r.Ceiling)
            if (Covers(d, x)) return !(y <= LineY(d, x) - RoomEps);
        return false;
    }

    /// <summary>Map::IsPointAboveFloorDoors @0050DF10: the first floor door under x decides.</summary>
    static bool AboveFloor(Room r, float x, float y)
    {
        foreach (var d in r.Floor)
            if (Covers(d, x)) return !(LineY(d, x) + RoomEps <= y);
        return false;
    }

    /// <summary>Map::GetRoomInformationForPoint @0050E070: the rooms of the point's grid cell, in
    /// cell order, whose box holds x (inclusive) and that are under their ceiling and over their
    /// floor (1e-4 either way). The engine's pick among several (by angle) isn't needed here.</summary>
    public List<Room> RoomsAt(float x, float y)
    {
        var (gx, gy) = GridIndex(x, y);
        var l = new List<Room>();
        foreach (int id in Grid[gy * Gw + gx])
            if (ByMapId.TryGetValue(id, out var r) && (float)r.X0 <= x && x <= (float)r.X1 && BelowCeiling(r, x, y) && AboveFloor(r, x, y))
                l.Add(r);
        return l;
    }

    /// <summary>Map::GetRoomIDForPoint @00515F10 (GRAP): -1 off the map (0 ≤ x &lt; width, 0 ≤ y &lt; height) or in no
    /// room; else the one room <see cref="RoomsAt"/> gives, or among several (a point on a shared floor/ceiling)
    /// GetRoomInformationForPoint's pick: (dx, dy) = room centre (+3C) − point, normalised; angle = acos(−ny),
    /// 2π − that when nx &gt; 0; the smallest wins (the first on a tie); a point at a centre takes that room.</summary>
    public int RoomIdAt(float x, float y)
    {
        if (!(0f <= x && x < (float)Width && 0f <= y && y < (float)Height)) return -1;
        var at = RoomsAt(x, y);
        if (at.Count == 0) return -1;
        if (at.Count == 1) return at[0].MapId;
        int best = -1;
        float bestA = float.MaxValue;
        foreach (var r in at)
        {
            double dx = r.Cx - x, dy = r.Cy - y;
            if (dx == 0 && dy == 0) return r.MapId;
            double inv = Math.Sqrt(1.0 / (dx * dx + dy * dy));
            float nx = (float)(inv * dx), ny = (float)(inv * dy);
            double a = Math.Acos(-ny);
            if (nx > 0) a = 2 * Math.PI - a;
            if (a < bestA) { bestA = (float)a; best = r.MapId; }
        }
        return best;
    }

    Room? RoomById(int id) => id >= 0 && ByMapId.TryGetValue(id, out var r) ? r : null;

    /// <summary>Map::GetNearbyFloorInformation @00513690: the point's room and two neighbours on each
    /// side (left, left's left, right, right's right); on a boundary between two rooms, both
    /// (ordered by floor-left x) with one neighbour outward each.</summary>
    public List<Room> NearbyFloorRooms(float x, float y)
    {
        var at = RoomsAt(x, y);
        var l = new List<Room>();
        if (at.Count == 0) return l;                                 // the engine reads garbage here
        if (at.Count == 1)
        {
            var r = at[0];
            l.Add(r);
            if (RoomById(r.LeftN) is Room a) { l.Add(a); if (RoomById(a.LeftN) is Room aa) l.Add(aa); }
            if (RoomById(r.RightN) is Room b) { l.Add(b); if (RoomById(b.RightN) is Room bb) l.Add(bb); }
            return l;
        }
        Room lo = at[1], hi = at[0];
        if ((float)at[0].Fl.X < (float)at[1].Fl.X) (lo, hi) = (at[0], at[1]);
        l.Add(lo); l.Add(hi);
        if (RoomById(lo.LeftN) is Room c) l.Add(c);
        if (RoomById(hi.RightN) is Room d) l.Add(d);
        return l;
    }

    /// <summary>Map::IsRegionBlockedByVerticalWall @005137A0: walls on the moving side (right list
    /// going right, left list going left) solid to the creature (perm below its own), with x in
    /// [x0, x1] and overlapping [top, bottom]. The shift: going right the largest wall − x1 − 0.1,
    /// going left the smallest wall − x0 + 0.1.</summary>
    public static bool RegionBlocked(List<Room> rooms, int perm, float x0, float x1, float top, float bottom, bool right, out float shift)
    {
        shift = right ? -float.MaxValue : float.MaxValue;
        bool hit = false;
        foreach (var r in rooms)
            foreach (var w in right ? r.Right : r.Left)
            {
                float wx = (float)w.S.X, wy0 = (float)w.S.Y, wy1 = (float)w.E.Y;
                if (w.Perm >= perm || wx < x0 || x1 < wx) continue;
                if (!(wy0 <= top && top <= wy1 || wy0 <= bottom && bottom <= wy1 || top <= wy0 && wy0 <= bottom || top <= wy1 && wy1 <= bottom))
                    continue;
                hit = true;
                double v = right ? (double)wx - x1 - Tenth : (double)wx - x0 + Tenth;
                if (right ? shift < v : v < shift) shift = (float)v;
            }
        return hit;
    }

    struct Snap { public bool Found; public float X, Y, Gap; public Door? Door; }

    /// <summary>Map::SnapPointsToFloor @00513910 for one point: the highest floor line (solid to the
    /// creature) over x less than 50 below it, at floor − 0.1. The door it reports is the found
    /// floor whose start is furthest along the moving direction (a separate running pick).</summary>
    static Snap SnapPoint(List<Room> rooms, int perm, bool right, float px, float py)
    {
        var s = new Snap();
        float best = float.MaxValue, doorX = right ? -float.MaxValue : float.MaxValue;
        foreach (var r in rooms)
            foreach (var f in r.Floor)
            {
                if (f.Perm >= perm || !Covers(f, px)) continue;
                double fyd = LineY(f, px);
                float fy = (float)fyd;
                if (!(fyd - py < SnapReach && fy <= best)) continue;
                s.Found = true; s.X = px; s.Y = (float)((double)fy - Tenth); s.Gap = (float)(fyd - py);
                best = fy;
                float sx = (float)f.S.X;
                if (right ? doorX < sx : sx < doorX) { s.Door = f; doorX = sx; }
            }
        return s;
    }

    /// <summary>Map::SnapFeetToFloor @00513B20: both feet found → the smaller gap is planted (the down
    /// foot on a tie); one found → both retried 10 px along (+10 if the found foot is the left one,
    /// the up foot counting as left on a tie); none → fall where the down foot is.</summary>
    static (float x, float y, Door? door, bool swap, bool fall) SnapFeet(List<Room> rooms, int perm, bool right,
                                                                         float dx, float dy, float ux, float uy)
    {
        var d = SnapPoint(rooms, perm, right, dx, dy);
        var u = SnapPoint(rooms, perm, right, ux, uy);
        if (d.Found && u.Found) return d.Gap <= u.Gap ? (d.X, d.Y, d.Door, false, false) : (u.X, u.Y, u.Door, true, false);
        if (!d.Found && !u.Found) return (dx, dy, null, false, true);
        float step = d.Found ? (dx < ux ? RetryStep : -RetryStep) : (ux <= dx ? RetryStep : -RetryStep);
        dx += step; ux += step;
        d = SnapPoint(rooms, perm, right, dx, dy);
        u = SnapPoint(rooms, perm, right, ux, uy);
        if (!d.Found) return u.Found ? (u.X, u.Y, u.Door, true, false) : (dx, dy, null, false, true);
        if (u.Found && !(d.Gap <= u.Gap)) return (u.X, u.Y, u.Door, true, false);
        return (d.X, d.Y, d.Door, false, false);
    }

    /// <summary>Map::CalculateGradients @00513DA0: the planted floor's dy/dx clamped to ±1, as uphill
    /// or downhill for the way the creature faces.</summary>
    static (float up, float down) Gradients(bool fall, bool facingRight, Door? door)
    {
        if (fall || door == null) return (0f, 0f);
        float k = (float)((double)(float)door.D.Y / (float)door.D.X);
        if (k == 0f) return (0f, 0f);
        k = k > 1f ? 1f : k < -1f ? -1f : k;
        if (facingRight) return k >= 0f ? (0f, k) : (-k, 0f);
        return k >= 0f ? (k, 0f) : (0f, -k);
    }

    /// <summary>
    /// Map::TestNewUpFootInRoomSystem @00513E80 as UpdateFeet calls it. The region swept since the
    /// last commit: from the old up foot's x to the box's far side in the way the up foot moved,
    /// from the higher of the two tops to the lower of the two up feet. A wall there shifts both feet
    /// back; then the feet snap to the floors of the rooms around the down foot.
    /// </summary>
    public FootResult TestNewUpFoot(float downX, float downY, float prevUpX, float prevUpY, float upX, float upY,
                                    float left, float right, float prevTop, float top, int perm, bool facingRight)
    {
        var res = new FootResult();
        float y0 = top <= prevTop ? top : prevTop;
        float y1 = prevUpY <= upY ? upY : prevUpY;
        bool goingRight = !(upX <= prevUpX);
        float x0 = goingRight ? prevUpX : left, x1 = goingRight ? right : prevUpX;
        var rooms = NearbyFloorRooms(downX, downY);
        if (RegionBlocked(rooms, perm, x0, x1, y0, y1, goingRight, out float shift))
        {
            res.Blocked = true;
            res.WallSide = goingRight ? 1 : 0;
            downX += shift; upX += shift;
        }
        var (x, y, door, swap, fall) = SnapFeet(rooms, perm, goingRight, downX, downY, upX, upY);
        (res.DownX, res.DownY, res.Swap, res.Fall) = (x, y, swap, fall);
        (res.SlopeUp, res.SlopeDown) = Gradients(fall, facingRight, door);
        return res;
    }

    /// <summary>
    /// Map::ShiftCreatureAlongFloor @005140B0 (holding hands with the pointer): both feet move by
    /// <paramref name="dx"/>. The region tested for walls: from the box's side (+0x13BC/+0x13C0) moved by dx to the
    /// feet's far x the other way, from the top (+0x13C4) to the lower foot. A wall shifts both feet back; then the feet
    /// snap to the floors around the (unmoved) down foot. No gradients (the caller zeroes the slope loci).
    /// </summary>
    public FootResult ShiftAlongFloor(float downX, float downY, float upX, float upY, float left, float right, float top,
                                      int perm, float dx)
    {
        var res = new FootResult();
        float bottom = upY <= downY ? downY : upY;
        float minX = upX <= downX ? upX : downX, maxX = upX <= downX ? downX : upX;
        bool goingRight = dx > 0f;
        float x0 = goingRight ? minX : left + dx, x1 = goingRight ? right + dx : maxX;
        var rooms = NearbyFloorRooms(downX, downY);
        bool blocked = RegionBlocked(rooms, perm, x0, x1, top, bottom, goingRight, out float shift);
        float nd = downX + dx, nu = upX + dx;
        if (blocked)
        {
            res.Blocked = true;
            res.WallSide = goingRight ? 1 : 0;
            nd += shift; nu += shift;
        }
        var (x, y, _, swap, fall) = SnapFeet(rooms, perm, goingRight, nd, downY, nu, upY);
        (res.DownX, res.DownY, res.Swap, res.Fall) = (x, y, swap, fall);
        return res;
    }
}
