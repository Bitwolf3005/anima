namespace Anima.C2E.Map;

/// <summary>
/// The engine's line of sight on the room system: Map::CanPointSeePoint
/// @0050F4D0 walks the straight line from the viewer to the target room by room. In each room it
/// finds the first door (room +0x58 list order) the line crosses; a door solid to the viewer
/// (perm below the viewer's) blocks the view, an open one hands the walk to the room on its other
/// side. Floats as the engine keeps them (from the disassembly): x87 sums in
/// double, rounded to float where it stores.
/// </summary>
public sealed partial class WorldMap
{
    const double SightDone2 = 0.01;            // __real@4@3ff8a3d70a (005AE6D8): squared distance left

    /// <summary>Map::DoesPathCrossOrTouchLine @0050DC90: where the path p + u·path (u in [0, 1])
    /// meets the line ls + t·lv (t in [0, 1]).</summary>
    static bool CrossOrTouch(float px, float py, float vx, float vy, Door d, out float hx, out float hy)
    {
        hx = hy = 0;
        float lx = (float)d.D.X, ly = (float)d.D.Y, sx = (float)d.S.X, sy = (float)d.S.Y;
        double den = (double)vx * ly - (double)vy * lx;
        if (den == 0.0) return false;
        float denf = (float)den;
        float dxf = (float)((double)px - sx);
        double dy = (double)py - sy;                     // FST: the stack keeps it unrounded
        float dyf = (float)dy;
        double t = (dy * vx - (double)dxf * vy) / denf;
        if (t < 0.0 || !(t <= 1.0)) return false;
        double u = ((double)dyf * lx - (double)dxf * ly) / denf;
        float uf = (float)u;
        if (u < 0.0 || !(uf <= 1.0f)) return false;
        hx = (float)((double)uf * vx + px);
        hy = (float)((double)(float)((double)uf * vy) + py);
        return true;
    }

    /// <summary>Map::IsCreatureLocationValidInRoomSystem @005101C0 (TMVF/MVFT through SkeletalCreature::TestMoveBy
    /// @00428DD0). GetCreaturePoints @005100F0 makes three lines: left foot up to the top, right foot up to the top,
    /// and the top between them. AreLinesValidInRoomSystem @0050FDB0: the right foot has to be in a room; then no
    /// door solid to the creature (perm below its own) of the rooms in the grid cells from (min foot x, top) to
    /// (max foot x, max foot y) may cross or touch a line.</summary>
    public bool IsCreatureLocationValid(float lx, float ly, float rx, float ry, float top, int perm)
    {
        float minX = rx <= lx ? rx : lx, maxX = rx <= lx ? lx : rx, maxY = ry <= ly ? ly : ry;
        var lines = new (float x, float y, float vx, float vy)[]
        {
            (lx, ly, 0f, top - ly), (rx, ry, 0f, top - ry), (lx, top, rx - lx, 0f),
        };
        return AreLinesValid(lines, minX, top, maxX, maxY, perm);
    }

    /// <summary>Map::AreLinesValidInRoomSystem @0050FDB0 (starts[], ends[], min, max, perm, n): the second line's
    /// start has to be in a room (GetRoomInformationForPoint); then no door with perm (+8) below <paramref name="perm"/>
    /// of the rooms in the grid cells from min to max (GetRoomsOverlappingRegion) may cross or touch a line. Each
    /// line's vector is end − start, stored as a float.</summary>
    bool AreLinesValid((float x, float y, float vx, float vy)[] lines, float minX, float minY, float maxX, float maxY, int perm)
    {
        if (RoomsAt(lines[1].x, lines[1].y).Count == 0) return false;
        foreach (var room in RoomsIn(minX, minY, maxX, maxY))
            foreach (var d in room.Doors)
            {
                if (d.Perm >= perm) continue;
                foreach (var (x, y, vx, vy) in lines)
                    if (CrossOrTouch(x, y, vx, vy, d, out _, out _)) return false;
            }
        return true;
    }

    /// <summary>Map::IsAgentLocationValidInRoomSystem @0050FF90: a diamond through the midpoints of the box's edges,
    /// x1 = x + (w − 1), xm = x + (w − 1)·0.5 (floats, one rounding each, disasm): lines (x, ym)→(xm, y),
    /// (xm, y)→(x1, ym), (x1, ym)→(xm, y1), (xm, y1)→(x, ym); the room test is on the top middle (xm, y), the region
    /// (x, y)–(x1, y1).</summary>
    public bool IsAgentLocationValid(float x, float y, float w, float h, int perm)
    {
        float w1 = w - 1f, h1 = h - 1f;
        float x1 = x + w1, y1 = y + h1;
        float xm = (float)(w1 * 0.5 + x), ym = (float)(h1 * 0.5 + y);
        var lines = new (float x, float y, float vx, float vy)[]
        {
            (x, ym, xm - x, y - ym), (xm, y, x1 - xm, ym - y), (x1, ym, xm - x1, y1 - ym), (xm, y1, x - xm, ym - y1),
        };
        return AreLinesValid(lines, x, y, x1, y1, perm);
    }

    /// <summary>Map::IsAgentLocationValidInRectangle @00510060 → ArePointsInRectangle @0050FD50 (Agent::TestMoveTo in a
    /// vehicle): the diamond's four corners (xm, y), (xm, y1), (x, ym), (x1, ym) each strictly inside (l, r) × (t, b);
    /// a point fails on x ≤ l, r ≤ x, y ≤ t or b ≤ y (so NaN passes, as there).</summary>
    public static bool IsAgentLocationValidInRectangle(float x, float y, float w, float h, float l, float r, float t, float b)
    {
        float w1 = w - 1f, h1 = h - 1f;
        float xm = (float)(w1 * 0.5 + x), ym = (float)(h1 * 0.5 + y), x1 = w1 + x, y1 = h1 + y;
        bool Out(float px, float py) => px <= l || r <= px || py <= t || b <= py;
        return !(Out(xm, y) || Out(xm, y1) || Out(x, ym) || Out(x1, ym));
    }

    /// <summary>Map::FindSafeAgentLocation @0050F6F0 (Agent::MoveToSafePlace @0048CE00, MVSF on a non-creature): from
    /// (x, y), in 5 px steps (@005AE660), <see cref="IsAgentLocationValid"/> at: 100 steps up at x; then for 100
    /// columns x ∓ 5k (k = 1..100; left column, then right) 100 steps up each; then the same downwards. Each column
    /// restarts at y; the first step is taken before the first test. False when nothing is valid.</summary>
    public bool FindSafeAgentLocation(float x, float y, float w, float h, int perm, out float ox, out float oy)
    {
        bool Column(float cx, float step, out float py)
        {
            py = y;
            for (int i = 0; i < 100; i++)
            {
                py += step;
                if (IsAgentLocationValid(cx, py, w, h, perm)) return true;
            }
            return false;
        }
        foreach (float step in new[] { -5f, 5f })
        {
            ox = x;
            if (Column(x, step, out oy)) return true;
            float l = x - 5f, r = x + 5f;
            for (int k = 0; k < 100; k++, l -= 5f, r += 5f)
            {
                ox = l; if (Column(l, step, out oy)) return true;
                ox = r; if (Column(r, step, out oy)) return true;
            }
        }
        ox = oy = 0;
        return false;
    }

    struct Reach { public bool Reached, Blocked, Vertex; public float X, Y; public Door? Door; public int Room; }

    /// <summary>Map::DoesPathReachRoomBoundary @0050F250: the first door of the room the path crosses
    /// (a crossing at the start point doesn't count). An open door crossed at one of its ends is
    /// passed over (remembered); if only such ends are found, the last one is the result, as a
    /// vertex with no door.</summary>
    static Reach RoomBoundary(Room room, float px, float py, float vx, float vy, int perm)
    {
        var r = new Reach();
        float sx = 0, sy = 0;
        foreach (var d in room.Doors)
        {
            if (!CrossOrTouch(px, py, vx, vy, d, out float hx, out float hy) || hx == px && hy == py) continue;
            r.Reached = true;
            bool blocked = d.Perm < perm;
            bool vertex = hx == (float)d.S.X && hy == (float)d.S.Y || hx == (float)d.E.X && hy == (float)d.E.Y;
            if (!blocked && vertex) { sx = hx; sy = hy; continue; }
            r.X = hx; r.Y = hy; r.Door = vertex ? null : d; r.Blocked = blocked; r.Vertex = vertex;
            return r;
        }
        if (r.Reached) { r.X = sx; r.Y = sy; r.Door = null; r.Blocked = false; r.Vertex = true; }
        return r;
    }

    /// <summary>Map::DoesPathReachSurroundingRoomBoundary @0050F3A0: RoomBoundary in each room the
    /// point is in (GetRoomInformationForPoint order); the first blocked or mid-door hit wins, else
    /// the last vertex hit. False if the point is in no room.</summary>
    bool SurroundingBoundary(float px, float py, float vx, float vy, int perm, out Reach res)
    {
        res = new Reach();
        var rooms = RoomsAt(px, py);
        if (rooms.Count == 0) return false;
        var keep = new Reach();
        foreach (var room in rooms)
        {
            var r = RoomBoundary(room, px, py, vx, vy, perm);
            if (!r.Reached) continue;
            r.Room = room.MapId;
            if (r.Blocked || !r.Vertex) { res = r; return true; }
            keep = r;
        }
        if (keep.Reached) { res = keep; res.Door = null; res.Blocked = false; res.Vertex = true; }
        return true;
    }

    /// <summary>Map::CanPointSeePoint @0050F4D0. Returns false if the viewer's point is off the map
    /// or in no room (the caller then counts the target as unseen); otherwise <paramref name="seen"/>
    /// says whether the line reaches the target before a door solid to <paramref name="perm"/>.</summary>
    public bool CanPointSeePoint(float fx, float fy, float tx, float ty, int perm, out bool seen)
    {
        seen = false;
        if (!(0f <= fx && fx < (float)Width && 0f <= fy && fy < (float)Height)) return false;
        float vx = (float)((double)tx - fx), vy = (float)((double)ty - fy);
        if (!SurroundingBoundary(fx, fy, vx, vy, perm, out var r)) return false;
        if (!r.Reached) { seen = true; return true; }
        if (r.Blocked) return true;
        int room = r.Room;
        // Ours: the engine has no limit; a cap keeps a degenerate map from hanging the host.
        for (int guard = 0; guard < 10000; guard++)
        {
            double dx = (double)tx - r.X, dy = (double)ty - r.Y;
            if (dx * dx + dy * dy < SightDone2) break;
            vx = (float)dx; vy = (float)dy;
            float cx = r.X, cy = r.Y;
            if (r.Vertex)
            {
                SurroundingBoundary(cx, cy, vx, vy, perm, out r);
                room = r.Reached ? r.Room : room;
            }
            else
            {
                room = r.Door!.RoomA == room ? r.Door.RoomB : r.Door.RoomA;   // GetAlternativeParent @00516E20
                // Ours: a door out of an exported cut leads nowhere; the engine has the room.
                r = RoomById(room) is Room next ? RoomBoundary(next, cx, cy, vx, vy, perm) : new Reach();
            }
            if (!r.Reached) break;
            if (r.Blocked) return true;
        }
        seen = true;
        return true;
    }
}
