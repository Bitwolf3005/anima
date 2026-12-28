using System.Text.Json;

namespace Anima.C2E.Physics;

// The engine's agent movement, ported line for line from a reference model that matches 30 live
// traces bit for bit. The engine works on the x87 at
// 53-bit precision: a double here is the stack, F() is every store to a float. Keep the order of
// the arithmetic as it is; reordering changes the last bit. Engine functions:
//   Map::MoveAgentInsideRoomSystem @00512A00, IsAgentPathBlockedByRoomSystem @00511850,
//   DoesPathIntersectLine @0050DAD0, CalculateCollisionVelocityAndElapsedTime @0050E810,
//   CalculateSlideAccelerationAndSlideVelocity @0050E740, GetReflectionFromVertex @0050E9B0,
//   Vector2D::Reflect @0050F170, IsPointInsideRoom @0050E2A0.

public static class PhysicsCore
{
    public static double F(double x) => (float)x;
    /// <summary>ELAS @00455190: (float)(n × 0.01f) on the x87 (FILD, FMUL float, FSTP); the product is exact in a double.</summary>
    public static double Percent(int n) => F(n * Small);
    /// <summary>AERO @00455220 / FRIC @00454FC0: (float)(1.0f − n × 0.01f), unrounded until the store (FRIC 100 → 1.49e-8,
    /// not 0; the Agent ctor's own FRIC 100 default stores 0.0 directly).</summary>
    public static double LessPercent(int n) => F(1.0 - n * Small);

    static float Bits(uint u) => BitConverter.UInt32BitsToSingle(u);
    public static readonly double EpsDist2 = Bits(0x38D1B717);   // 1e-4f
    static readonly double Small = Bits(0x3C23D70A);             // 0.01f
    static readonly double Tenth = Bits(0x3DCCCCCD);             // 0.1f
    static readonly double HalfPi = Bits(0x3FC90FDB);
    static readonly double Pi = Bits(0x40490FDB);
    public const double FltMax = 3.4028234663852886e38;

    /// <summary>DoesPathIntersectLine: the point on the path backed off 0.1 px, and the point on the line.</summary>
    static bool PathIntersect((double X, double Y) p1, (double X, double Y) path, (double X, double Y) l1,
                              (double X, double Y) lv, out (double X, double Y) hit, out (double X, double Y) on)
    {
        hit = on = default;
        double den = F(path.X * lv.Y - path.Y * lv.X);
        if (den == 0.0) return false;
        // @0050DAD0 disasm: dx is FSTP'd to float; dy is FST'd (t uses the unrounded stack value, u the float);
        // t continues while t <= 1 (TEST AH,0x41 / JZ: only t > 1 fails; the decompile shows "<").
        double dx = F(p1.X - l1.X), dy = p1.Y - l1.Y;
        double t = F((dy * path.X - dx * path.Y) / den);
        if (!(0.0 <= t && t <= 1.0)) return false;
        double u = F((F(dy) * lv.X - dx * lv.Y) / den);
        if (u < 0.0) return false;
        double lenp = F(Math.Sqrt(path.X * path.X + path.Y * path.Y));
        double lend = Math.Sqrt(lv.X * lv.X + lv.Y * lv.Y);
        double c = (path.X * lv.X + path.Y * lv.Y) / (lend * lenp);
        double ang = Math.Acos(Math.Max(-1.0, Math.Min(1.0, c)));
        if (ang > HalfPi) ang = Pi - ang;
        double s = Math.Sin(ang);
        double m = s == 0.0 ? Tenth : Tenth / s;
        m = m / lenp;
        if (!(u <= m + 1.0)) return false;
        double k = (u > 1.0 ? 1.0 : u) - m;
        if (k < 0.0) k = 0.0;
        hit = (F(F(k * path.X) + p1.X), F(k * path.Y + p1.Y));
        on = (F(t * lv.X + l1.X), F(F(t * lv.Y) + l1.Y));
        return true;
    }

    sealed class Hit
    {
        public double D2 = FltMax;
        public bool Found, Vertex, Interior;
        public Door? Door;
        public (double X, double Y) Point, Edge, Disp, Corner;
    }

    /// <summary>OBST: Agent::GetDistanceToObstacle @0048D030 for a free agent (movement status 0; 3 = in a vehicle,
    /// <see cref="ObstacleDistanceInRect"/>; any other status FLT_MAX), through
    /// Map::TestForAgentCollisionInRoomSystem @00512040: the box's free travel along dir (0 left, 1 right, 2 up,
    /// 3 down) up to range (RNGE) before a wall or door it can't pass (its PERM); FLT_MAX if nothing is hit.
    /// The engine's own early-outs (box ≤ 1 px, range &lt; 1, perm outside 0-100) leave its hit flag unset
    /// (an uninitialised local); taken here as no hit.</summary>
    public static double ObstacleDistance(WorldMap map, double x, double y, double w, double h, int dir, double range, int perm)
    {
        if (w <= 1 || h <= 1 || perm < 0 || perm > 100 || ObstacleDir(dir, range) is not { } v) return FltMax;
        var hit = PathBlocked(map, x, y, w, h, v, perm);
        return hit == null ? FltMax : F(Math.Sqrt(hit.D2));
    }

    /// <summary>The Map::TestFor*Collision* path vector: range &lt; 1 or a direction outside 0-3 returns before the hit
    /// flag is set (an uninitialised local in GetDistanceToObstacle); taken as no hit.</summary>
    static (double X, double Y)? ObstacleDir(int dir, double range)
    {
        if (range < 1) return null;
        double d = F(range);
        return dir switch { 0 => (-d, 0.0), 1 => (d, 0.0), 2 => (0.0, -d), 3 => (0.0, d), _ => null };
    }

    /// <summary>OBST for a creature on the map: SkeletalCreature::GetDistanceToObstacle @00428F30 (movement status 0) →
    /// Map::TestForCreatureCollisionInRoomSystem @00512150 (no size test; perm 0-100) → IsCreaturePathBlockedByRoomSystem
    /// with the feet (+0x13D4, +0x13DC) and top (+0x13C4).</summary>
    public static double CreatureObstacleDistance(WorldMap map, (double X, double Y) fa, (double X, double Y) fb, double top,
                                                  int dir, double range, int perm)
    {
        if (perm < 0 || perm > 100 || ObstacleDir(dir, range) is not { } v) return FltMax;
        var hit = CreaturePathBlocked(map, fa, fb, top, v, perm);
        return hit is { } h ? F(Math.Sqrt(h.D2)) : FltMax;
    }

    /// <summary>OBST in a vehicle (movement status 3): Map::TestForAgentCollisionInRectangle @00511E60 (box &gt; 1 px)
    /// → IsAgentPathBlockedByRectangle against the cabin.</summary>
    public static double ObstacleDistanceInRect(double x, double y, double w, double h, int dir, double range,
                                                double l, double r, double t, double b)
    {
        if (w <= 1 || h <= 1 || ObstacleDir(dir, range) is not { } v) return FltMax;
        var hit = AgentPathBlockedByRect(x, y, w, h, v, l, r, t, b);
        return hit is { } k ? F(Math.Sqrt(k.D2)) : FltMax;
    }

    /// <summary>OBST for a creature in a vehicle: Map::TestForCreatureCollisionInRectangle @00511F60 (range only) →
    /// IsCreaturePathBlockedByRectangle against the cabin.</summary>
    public static double CreatureObstacleDistanceInRect((double X, double Y) fa, (double X, double Y) fb, double top,
                                                        int dir, double range, double l, double r, double t, double b)
    {
        if (ObstacleDir(dir, range) is not { } v) return FltMax;
        var hit = CreaturePathBlockedByRect(fa, fb, top, v, l, r, t, b);
        return hit is { } k ? F(Math.Sqrt(k.D2)) : FltMax;
    }

    /// <summary>IsAgentPathBlockedByRoomSystem: the nearest hit of the agent's diamond on the path, or null.</summary>
    static Hit? PathBlocked(WorldMap map, double x, double y, double w, double h, (double X, double Y) v, int perm)
    {
        double fw = F(w - 1.0), fh = F(h - 1.0);
        double hw = F(fw * 0.5), hh = F(fh * 0.5);
        double slope = F(fh / fw);
        double vx = v.X, vy = v.Y;
        (double X, double Y) p1, p2;
        double a3, b3;
        double sv = vx != 0.0 ? F(vy / vx) : double.NaN;
        if (vx != 0.0 && -slope <= sv && sv <= slope)       // mostly horizontal
        {
            p1 = (F(x + hw), y);
            p2 = (vx > 0.0 ? F(x + fw) : x, F(y + hh));
            a3 = hw; b3 = fh;
        }
        else                                                // mostly vertical
        {
            p1 = (x, F(y + hh));
            p2 = (F(x + hw), vy > 0.0 ? F(y + fh) : y);
            a3 = fw; b3 = hh;
        }
        var p3 = (F(x + a3), F(y + b3));
        double bx0, bx1, by0, by1;
        // @005119DB disasm: (x + vx) + fw and (fh + y) + vy on the stack, one FSTP each
        if (vx <= 0.0) { bx0 = F(x + vx); bx1 = F(fw + x); } else { bx0 = x; bx1 = F((x + vx) + fw); }
        if (vy <= 0.0) { by0 = F(y + vy); by1 = F(fh + y); } else { by0 = y; by1 = F((fh + y) + vy); }
        var rooms = map.RoomsIn(bx0, by0, bx1, by1);
        if (WorldMap.RegionInsideSameRoom(rooms, bx0, by0, bx1, by1)) return null;
        var e1 = (F(p2.X - p1.X), F(p2.Y - p1.Y));
        var e2 = (F(p3.Item1 - p2.X), F(p3.Item2 - p2.Y));
        var neg = (-vx, -vy);
        var best = new Hit();
        Span<(double, double)> pts = stackalloc (double, double)[3];
        foreach (var r in rooms)
        {
            if (!(r.X0 < bx1 + 0.5 && bx0 - 0.5 < r.X1 && r.Y0 < by1 + 0.5 && by0 - 0.5 < r.Y1 && r.MinPerm < perm))
                continue;
            foreach (var dr in r.Doors)
            {
                if (!(dr.X0 < bx1 + 0.5 && bx0 - 0.5 < dr.X1 && dr.Y0 < by1 + 0.5 && by0 - 0.5 < dr.Y1 && dr.Perm < perm))
                    continue;
                for (int i = 0; i < 3; i++)
                {
                    (double X, double Y) p = i == 0 ? p1 : i == 1 ? p2 : p3;
                    var edge = i == 2 ? e2 : e1;
                    if (PathIntersect(p, v, dr.S, dr.D, out var hit, out _))
                    {
                        // @00510AC4 disasm: d2 unrounded against the stored float best, then FSTP'd
                        double d2 = (hit.X - p.X) * (hit.X - p.X) + (hit.Y - p.Y) * (hit.Y - p.Y);
                        if (d2 < best.D2)
                            best = new Hit { D2 = F(d2), Found = true, Vertex = false, Door = dr, Point = hit, Edge = edge,
                                             Disp = (F(hit.X - p.X), F(hit.Y - p.Y)) };
                    }
                }
                foreach (var corner in new[] { dr.S, dr.E })
                    for (int j = 0; j < 2; j++)
                    {
                        var (a, b, edge) = j == 0 ? (p1, p2, e1) : (p2, p3, e2);
                        if (PathIntersect(corner, neg, a, edge, out var hit, out var on))
                        {
                            double d2 = (hit.X - corner.X) * (hit.X - corner.X) + (hit.Y - corner.Y) * (hit.Y - corner.Y);
                            if (d2 <= best.D2)
                                best = new Hit
                                {
                                    D2 = F(d2), Found = true, Vertex = true, Corner = corner, Edge = edge,
                                    Interior = !(on == a || on == b),
                                    Point = (F((on.X - hit.X) + corner.X), F(F(on.Y - hit.Y) + corner.Y)),
                                    Disp = (F(corner.X - hit.X), F(corner.Y - hit.Y)),
                                };
                            break;
                        }
                    }
            }
        }
        return best.Found ? best : null;
    }

    static (double, double) Reflect((double X, double Y) v, (double X, double Y) w)
    {
        double f = (w.X * v.X + v.Y * w.Y) * 2.0 / (w.X * w.X + w.Y * w.Y);
        return (F(f * w.X - v.X), F(f * w.Y - v.Y));
    }

    static (double X, double Y) Unit(double x, double y)
    {
        if (x == 0.0 && y == 0.0) return (0.0, 0.0);
        double k = Math.Sqrt(1.0 / (x * x + y * y));
        return (F(k * x), F(k * y));
    }

    /// <summary>GetReflectionFromVertex: the reflected velocity, the door standing in for the wall,
    /// and whether the agent's own edge is the wall (a single door ends there).
    /// @0050E9B0 (disasm): one door → it, with the reflection off <paramref name="edge"/> when <paramref name="reflectOffEdge"/>
    /// (the agent mover passes true), else (the creature mover) off the door's normal (−D.y, D.x), s = 2(n·v)/|n|² unrounded
    /// for x and FST'd to float for y; out bool true. Otherwise false: the doors on either side of −v (smallest acos, no clamp:
    /// a NaN wins x87's "below" test) or the collinear one. No doors, or none on a side and none collinear: DS reads
    /// uninitialised locals; ours keeps the first door (or none) and the edge.</summary>
    static ((double, double) r, Door door, bool useEdge) VertexReflection(
        WorldMap map, (double X, double Y) corner, (double X, double Y) v, (double, double) edge, int perm,
        bool reflectOffEdge = true)
    {
        var doors = new List<((double X, double Y) u, Door d)>();
        // GetRoomInformationForPoint (RoomsAt needs the side lists; physics.py's old map.json lacks them)
        foreach (var r in map.HasDoorLists || map.ByMapId.Values.Any(x => x.Floor.Count > 0)
                     ? map.RoomsAt((float)corner.X, (float)corner.Y) : map.RoomsIn(corner.X, corner.Y, corner.X, corner.Y))
            foreach (var dr in r.Doors)
            {
                if (dr.Perm >= perm || doors.Exists(x => ReferenceEquals(x.d, dr))) continue;
                if (dr.S == corner) doors.Add((Unit(dr.D.X, dr.D.Y), dr));
                else if (dr.E == corner) doors.Add((Unit(-dr.D.X, -dr.D.Y), dr));
            }
        if (doors.Count == 1)
        {
            if (reflectOffEdge) return (Reflect(v, edge), doors[0].d, true);
            var D = doors[0].d.D;
            double nx = -D.Y;
            double s = ((D.X * v.Y + nx * v.X) * 2.0) / (nx * nx + D.X * D.X);
            return ((F(s * nx - v.X), F(D.X * F(s) - v.Y)), doors[0].d, true);
        }
        var n = Unit(-v.X, -v.Y);
        ((double X, double Y) u, Door d)? col = null, neg = null, pos = null;
        double angNeg = FltMax, angPos = FltMax;
        foreach (var (u, dr) in doors)
        {
            double cross = F(n.X * u.Y - n.Y * u.X);
            double ang = Math.Acos(n.Y * u.Y + n.X * u.X);        // __CIacos, no clamp (NaN past ±1)
            if (!(cross != 0.0)) col = (u, dr);                   // C3: equal or unordered
            else if (!(cross > 0.0)) { if (!(ang >= angNeg)) { angNeg = F(ang); neg = (u, dr); } }  // C0: below or unordered
            else if (!(ang >= angPos)) { angPos = F(ang); pos = (u, dr); }
        }
        if (neg == null && pos == null && col == null)              // DS: uninitialised w and door; keep going without a throw
            return (Reflect(v, edge), doors.Count > 0 ? doors[0].d : null!, false);
        static (double, double) Diff(((double X, double Y) u, Door) a, ((double X, double Y) u, Door) b)
            => (F(a.u.X - b.u.X), F(a.u.Y - b.u.Y));
        (double, double) wv;
        Door first, second;
        if (neg != null && pos != null) { wv = Diff(pos.Value, neg.Value); first = pos.Value.d; second = neg.Value.d; }
        else if (neg != null || pos != null)
        {
            var one = (neg ?? pos)!.Value;
            if (col == null) return (Reflect(v, one.u), one.d, false);
            wv = Diff(col.Value, one); first = col.Value.d; second = one.d;
        }
        else return (Reflect(v, col!.Value.u), col.Value.d, false);
        var rr = Reflect(v, wv);
        Door door;
        if (first.Horizontal != 1) door = second;
        else if (second.Horizontal != 1) door = first;
        else if (v.X < 0.0) door = first.E.X < second.E.X ? first : second;
        else door = first.E.X > second.E.X ? first : second;
        return (rr, door, false);
    }

    /// <summary>CalculateCollisionVelocityAndElapsedTime: the velocity at the hit and the elapsed fraction.</summary>
    static ((double X, double Y) vc, double dt) CollisionVelocity((double X, double Y) v0, (double X, double Y) acc,
                                                                  (double X, double Y) path, (double X, double Y) disp)
    {
        double Axis(double v, double a, double p, double d)
        {
            if (a == 0.0) return v;
            double r = F(Math.Sqrt(v * v + (a * d + a * d)));   // @0050E83A disasm: (a·d)·2 first, then + v², one sqrt, one FSTP
            return p < 0.0 ? -r : r;
        }
        var vc = (Axis(v0.X, acc.X, path.X, disp.X), Axis(v0.Y, acc.Y, path.Y, disp.Y));
        if (acc.X != 0.0 || acc.Y != 0.0)
            return acc.X == 0.0 ? (vc, F((vc.Item2 - v0.Y) / acc.Y)) : (vc, F((vc.Item1 - v0.X) / acc.X));
        if (v0.X != 0.0) return (vc, F(disp.X / v0.X));
        if (v0.Y != 0.0) return (vc, F(disp.Y / v0.Y));
        return (vc, 0.0);
    }

    /// <summary>CalculateSlideAccelerationAndSlideVelocity: (slide acceleration, slide velocity).</summary>
    static ((double X, double Y) acc, (double X, double Y) vel) Slide((double X, double Y) vc, (double X, double Y) wall,
                                                                       (double X, double Y) acc)
    {
        double ux = 0.0, uy = 0.0;
        if (!(wall.X == 0.0 && wall.Y == 0.0))
        {
            // @0050E740 disasm: k stays on the x87 stack (FSQRT, no store); ux/uy are FSTP'd to float
            double k = Math.Sqrt(1.0 / (wall.X * wall.X + wall.Y * wall.Y));
            ux = F(k * wall.X); uy = F(k * wall.Y);
        }
        double a = ux * acc.X + uy * acc.Y;                 // both dot products unrounded (FADDP, used from the stack)
        double b = ux * vc.X + uy * vc.Y;
        return ((F(ux * a), F(a * uy)), (F(ux * b), F(b * uy)));
    }

    static int WallOf(Door door, (double X, double Y) path)
    {
        if (door.Horizontal != 1) return path.X >= 0.0 ? 1 : 0;
        return path.Y * door.D.X - door.D.Y * path.X >= 0.0 ? 3 : 2;   // Map::CalculateWallFromDoorAndPath @0050E950 (x87, unstored)
    }

    /// <summary>One tick of MoveAgentInsideRoomSystem. Adds every collision to <paramref name="events"/>
    /// (the engine sends one message a tick, with the last). Does nothing to a stopped body.</summary>
    public static void Move(WorldMap map, PhysBody a, List<PhysHit>? events = null)
    {
        if (a.Stopped) return;
        double elas = a.Elas, fricf = a.Fric, aerof = a.Aero, g = a.Accg;
        var v = (X: a.Vx, Y: a.Vy);
        bool physics = (a.Attr & 128) != 0;
        if ((a.Attr & 64) == 0)                             // perm argument 0: no collisions, no drag
        {
            if (physics)
            {
                a.X = F((v.X + v.X) * 0.5 + a.X);
                a.Y = F((v.Y + g + v.Y) * 0.5 + a.Y);
                a.Vy = F(v.Y + g);
            }
            else { a.X = F(a.X + v.X); a.Y = F(v.Y + a.Y); }
            return;
        }
        double elapsed = 0.0, t = 1.0;
        bool sliding = false;
        (double X, double Y) accS = (0.0, 0.0), slideG = (0.0, g);
        int tries = 9;
        while (true)
        {
            (double X, double Y) nv, acc;
            double dx, dy;
            if (!physics) { nv = v; acc = (0.0, 0.0); dx = v.X; dy = v.Y; }
            else if (sliding)
            {
                nv = (F(accS.X * t + v.X), F(F(accS.Y * t) + v.Y));
                dx = F(accS.X * 0.5 + v.X);
                dy = F(F(accS.Y * 0.5) + v.Y);
                acc = accS;
            }
            else
            {
                double a1 = F(t * g + v.Y);
                nv = (F(v.X * aerof), F(a1 * aerof));
                dx = nv.X + v.X;
                dy = F(nv.Y + v.Y);
                dx = dx * 0.5;
                dy = F(dy * 0.5);
                acc = slideG;
            }
            var path = (X: F(dx * t), Y: F(dy * t));
            var hit = PathBlocked(map, a.X, a.Y, a.W, a.H, path, a.Perm);
            if (hit == null)
            {
                a.X = F(path.X + a.X); a.Y = F(path.Y + a.Y);
                (a.Vx, a.Vy) = nv;
                return;
            }
            var disp = hit.Disp;
            a.X = F(disp.X + a.X); a.Y = F(disp.Y + a.Y);
            bool collided = EpsDist2 <= hit.D2;
            (double X, double Y) vc;
            double dt;
            if (collided) (vc, dt) = CollisionVelocity(v, acc, path, disp);
            else (vc, dt) = (v, 0.0);
            bool useEdge = false, fricOn = true;
            Door dr;
            (double X, double Y) r, wvec;
            if (!hit.Vertex)
            {
                dr = hit.Door!;
                double f = vc.Y * dr.D.Y + vc.X * dr.D.X;            // unrounded on the x87 stack (disasm)
                f = (f + f) / (dr.D.X * dr.D.X + dr.D.Y * dr.D.Y);
                r = (F(f * dr.D.X - vc.X), F(f * dr.D.Y - vc.Y));
                wvec = dr.D;
            }
            else
            {
                var vv = (Small <= Math.Abs(vc.X) || Small <= Math.Abs(vc.Y)) ? vc : path;
                (r, dr, useEdge) = VertexReflection(map, hit.Corner, vv, hit.Edge, a.Perm);
                fricOn = !hit.Interior;
                wvec = (useEdge || hit.Interior) ? hit.Edge : dr.D;
            }
            int wall = WallOf(dr, path);
            if (!physics)                                   // plain reflection: no elas, fric or slide
            {
                events?.Add(new PhysHit(vc.X, vc.Y, wall));
                v = r;
            }
            else if (collided && useEdge)
            {
                events?.Add(new PhysHit(vc.X, vc.Y, wall));
                v = (F(r.X * elas), F(r.Y * elas));
                sliding = false;
            }
            else if ((collided || wall != 3) && !useEdge)
            {
                events?.Add(new PhysHit(vc.X, vc.Y, wall));
                var (px, py) = hit.Point;
                double l6c = F(py - vc.Y);
                double lbc = F(py + r.Y);
                double ldc = F(F(lbc - l6c) * 0.5);
                double lfc = F(py - F(ldc + l6c));
                double ome = F(1.0 - elas);
                double nvy = F(F(lfc * ome) + r.Y);
                double ax = px - vc.X;                              // x stays on the x87 stack (disasm)
                double xx = (px - (((px + r.X) - ax) * 0.5 + ax)) * ome + r.X;
                v = (F(xx), nvy);
                if (elas == 0.0)
                {
                    v = (F(xx * fricf), F(nvy * fricf));
                    // @00513044 disasm: x tested unrounded (FST, then FABS of the stack), y as the stored float
                    if (Math.Abs(xx * fricf) < 0.5 && Math.Abs(v.Y) < 0.5) { a.Vx = a.Vy = 0.0; return; }
                }
                sliding = false;
            }
            else
            {
                if (wall != 3) events?.Add(new PhysHit(vc.X, vc.Y, wall));   // vertex with the edge: message, then slide
                sliding = true;
                (accS, v) = Slide(vc, wvec, slideG);
                double fx = fricf * v.X;                            // @00512EFF: x tested unrounded off the stack
                if (fricOn) v = (F(fx), F(fricf * v.Y));            // off when a door end meets the middle of an edge
                if (fricOn && Math.Abs(fx) < 1.0 && Math.Abs(v.Y) < 1.0
                    && Math.Sqrt(accS.X * accS.X + accS.Y * accS.Y) <= (1.0 - fricf) * g)
                {
                    a.Vx = a.Vy = 0.0;
                    a.Stopped = true;
                    return;
                }
            }
            (a.Vx, a.Vy) = v;
            elapsed = F(dt + elapsed);
            t = F(1.0 - elapsed);
            if (t <= 0.0) return;
            if (--tries < 0) { a.Vx = a.Vy = 0.0; a.Stopped = true; return; }
        }
    }

    /// <summary>Map::IsCreaturePathBlockedByRoomSystem @00511C10 → IsCreaturePathBlockedByRoom @005111B0: the creature is
    /// GetCreaturePoints @005100F0's four points, the feet A (left) and B (right) and above each at the top's y. Each point
    /// moves along the path against every door it can't pass; the nearest hit wins, a foot on a floor (wall 3) also on a
    /// tie, and that marks it a foot landing. Then (disasm, s31) each door's start and end move along −v against the three
    /// edges A→A-top, B→B-top, A-top→B-top (per edge: start, then end): a hit is a vertex (door null, corner = the door end);
    /// on a floor door (wall 3) whose hit lands exactly on A or B it also wins a tie and is a foot landing (foot 0/1).
    /// d2 is compared unrounded against the stored float best; disp is F per axis.</summary>
    static (double D2, (double X, double Y) Point, (double X, double Y) Disp, Door? Door, bool FloorFoot, int Foot,
            bool Vertex, (double X, double Y) Corner)?
        CreaturePathBlocked(WorldMap map, (double X, double Y) fa, (double X, double Y) fb, double top, (double X, double Y) v, int perm)
    {
        double minX = Math.Min(fa.X, fb.X), maxX = Math.Max(fa.X, fb.X), maxY = Math.Max(fa.Y, fb.Y);
        double x0, x1, y0, y1;
        if (v.X <= 0.0) { x0 = F(minX + v.X); x1 = maxX; } else { x0 = minX; x1 = F(maxX + v.X); }
        if (v.Y <= 0.0) { y0 = F(top + v.Y); y1 = maxY; } else { y0 = top; y1 = F(maxY + v.Y); }
        var rooms = map.RoomsIn(x0, y0, x1, y1);
        if (WorldMap.RegionInsideSameRoom(rooms, x0, y0, x1, y1)) return null;
        Span<(double X, double Y)> pts = stackalloc (double, double)[4];
        pts[0] = fa; pts[1] = fb; pts[2] = (fa.X, top); pts[3] = (fb.X, top);
        // GetCreaturePoints @005100F0: edges start → end, direction FSTP'd (IsCreaturePathBlockedByRoomSystem)
        Span<(double X, double Y)> es = stackalloc (double, double)[3], ee = stackalloc (double, double)[3],
                                   ed = stackalloc (double, double)[3];
        es[0] = pts[0]; es[1] = pts[1]; es[2] = pts[2];
        ee[0] = pts[2]; ee[1] = pts[3]; ee[2] = pts[3];
        for (int k = 0; k < 3; k++) ed[k] = (F(ee[k].X - es[k].X), F(ee[k].Y - es[k].Y));
        var neg = (-v.X, -v.Y);
        double best = FltMax;
        (double, (double, double), (double, double), Door?, bool, int, bool, (double, double))? found = null;
        int foot = 0;
        foreach (var r in rooms)
        {
            if (!(r.X0 < x1 + 0.5 && x0 - 0.5 < r.X1 && r.Y0 < y1 + 0.5 && y0 - 0.5 < r.Y1 && r.MinPerm < perm)) continue;
            foreach (var dr in r.Doors)
            {
                if (!(dr.X0 < x1 + 0.5 && x0 - 0.5 < dr.X1 && dr.Y0 < y1 + 0.5 && y0 - 0.5 < dr.Y1 && dr.Perm < perm)) continue;
                int wall = WallOf(dr, v);
                for (int i = 0; i < 4; i++)
                {
                    var p = pts[i];
                    if (!PathIntersect(p, v, dr.S, dr.D, out var hit, out _)) continue;
                    double dx = hit.X - p.X, dy = hit.Y - p.Y;       // unrounded on the x87 stack
                    double d2 = dx * dx + dy * dy;
                    bool ff = wall == 3 && i < 2;
                    if (ff ? d2 <= best : d2 < best)
                    {
                        best = F(d2);
                        if (ff) foot = i;
                        found = (best, hit, (F(dx), F(dy)), dr, ff, foot, false, default);
                    }
                }
                for (int k = 0; k < 3; k++)
                    foreach (var c in new[] { dr.S, dr.E })
                    {
                        if (!PathIntersect(c, neg, es[k], ed[k], out var hit, out var on)) continue;
                        double dx = hit.X - c.X, dy = hit.Y - c.Y;
                        double d2 = dx * dx + dy * dy;
                        int at = on == fa ? 0 : on == fb ? 1 : -1;
                        bool ff = wall == 3 && at >= 0;
                        if (ff ? d2 <= best : d2 < best)
                        {
                            best = F(d2);
                            if (ff) foot = at;
                            var point = (F((on.X - hit.X) + c.X), F(c.Y + F(on.Y - hit.Y)));
                            found = (best, point, (F(c.X - hit.X), F(c.Y - hit.Y)), null, ff, foot, true, c);
                        }
                    }
            }
        }
        return found;
    }

    /// <summary>One tick of Map::MoveCreatureInsideRoomSystem @00513190, from SkeletalCreature::HandleMovementWhenAutonomous
    /// @00429070 while the creature falls (+0xC10 = 0): <paramref name="pos"/> is the down foot (+0x139C), the feet and top
    /// (+0x13D4/+0x13DC/+0x13C4) move with it, the velocity is +0xBB8. Gravity and AERO as for agents, no friction. A foot
    /// on a floor (with gravity) lands: the down foot goes to the hit point, the velocity to 0. Other hits reflect the
    /// velocity with ELAS, up to 9 sub-steps. Without attr 64 no collision test; without attr 128 no gravity.</summary>
    public static CreatureMove MoveCreature(WorldMap map, ref (double X, double Y) pos, (double X, double Y) fa,
        (double X, double Y) fb, double top, ref (double X, double Y) v, int attr, int perm, double elas, double aerof, double g)
    {
        var res = new CreatureMove();
        bool physics = (attr & 128) != 0;
        if ((attr & 64) == 0 || perm == 0)
        {
            if (!physics) { pos = (F(v.X + pos.X), F(v.Y + pos.Y)); return res; }
            pos = (F((v.X + v.X) * 0.5 + pos.X), F((v.Y + g + v.Y) * 0.5 + pos.Y));
            v = (v.X, F(v.Y + g));
            return res;
        }
        double elapsed = 0.0, t = 1.0;
        int tries = 9;
        while (true)
        {
            (double X, double Y) nv, acc, path;
            if (!physics) { nv = v; acc = (0.0, 0.0); path = (F(v.X * t), F(t * v.Y)); }
            else
            {
                nv = (F(v.X * aerof), F(F(t * g + v.Y) * aerof));
                acc = (0.0, g);
                path = (F((nv.X + v.X) * 0.5 * t), F(F(F(nv.Y + v.Y) * 0.5) * t));   // @005132D4: x one FSTP
            }
            var hit = CreaturePathBlocked(map, fa, fb, top, path, perm);
            if (hit == null)
            {
                pos = (F(path.X + pos.X), F(path.Y + pos.Y));
                v = nv;
                return res;
            }
            var (d2, point, disp, hdr, floorFoot, foot, vertex, corner) = hit.Value;
            res.Hit = true;
            pos = (F(disp.X + pos.X), F(disp.Y + pos.Y));
            fa = (F(fa.X + disp.X), F(fa.Y + disp.Y));
            fb = (F(fb.X + disp.X), F(fb.Y + disp.Y));
            top = F(disp.Y + top);
            double dt;
            (double X, double Y) vc;
            if (d2 < EpsDist2) { vc = v; dt = 0.0; }
            else (vc, dt) = CollisionVelocity(v, acc, path, disp);
            res.Vc = vc;
            Door dr;
            (double X, double Y) r;
            bool useEdge = false;
            if (!vertex)
            {
                dr = hdr!;
                double f = vc.Y * dr.D.Y + vc.X * dr.D.X;
                f = (f + f) / (dr.D.X * dr.D.X + dr.D.Y * dr.D.Y);
                r = (F(f * dr.D.X - vc.X), F(f * dr.D.Y - vc.Y));
            }
            else
            {
                // @00513190: the collision velocity, or the path when it is under 0.01 on both axes; the edge is an
                // unset local in DS (unused with reflectOffEdge false)
                var vv = (Small <= Math.Abs(vc.X) || Small <= Math.Abs(vc.Y)) ? vc : path;
                (r, dr, useEdge) = VertexReflection(map, corner, vv, (0.0, 0.0), perm, reflectOffEdge: false);
            }
            if (physics && floorFoot && !useEdge)
            {
                pos = point;
                v = (0.0, 0.0);
                res.Landed = true; res.Foot = foot; res.Wall = 3;
                return res;
            }
            res.Wall = WallOf(dr, path);
            if (!physics) v = r;
            else
            {
                var (px, py) = point;
                double l4c = F(py - vc.Y);
                double ld0 = F(F(py + r.Y) - l4c);
                double l98 = F(F(ld0 * 0.5) + l4c);
                double ome = F(1.0 - elas);
                double nvy = F(F(F(py - l98) * ome) + r.Y);
                double xx = (px - (((px + r.X) - (px - vc.X)) * 0.5 + (px - vc.X))) * ome + r.X;
                v = (F(xx), nvy);
            }
            elapsed = F(dt + elapsed);
            t = F(1.0 - elapsed);
            if (t <= 0.0) return res;
            if (--tries < 0) { v = (0.0, 0.0); return res; }
        }
    }

    /// <summary>Map::IsCreaturePathBlockedByRectangle @005105C0 (disasm): the creature's four points (feet A, B, and above
    /// each at the top's y) move along the path against the cabin sides it heads at: x &lt; 0 the left (0), x &gt; 0 the
    /// right (1), then y &lt; 0 the top (2), y &gt; 0 the bottom (3); x = 0 tests only 2 (y &lt; 0) or 3. The nearest hit
    /// wins: the squared distance is compared unrounded against the stored float best; a foot (point 0/1) on the bottom
    /// also wins a tie and marks a foot landing (its index kept from the last such win).</summary>
    static (double D2, (double X, double Y) Point, (double X, double Y) Disp, (double X, double Y) Dir, int Side, bool FloorFoot, int Foot)?
        CreaturePathBlockedByRect((double X, double Y) fa, (double X, double Y) fb, double top, (double X, double Y) v,
                                  double l, double r, double t, double b)
    {
        if (v.X == 0.0 && v.Y == 0.0) return null;
        Span<(double X, double Y)> pts = stackalloc (double, double)[4];
        pts[0] = fa; pts[1] = fb; pts[2] = (fa.X, top); pts[3] = (fb.X, top);
        Span<int> sides = stackalloc int[2];
        int n = 1;
        if (v.X != 0.0)
        {
            sides[0] = v.X < 0.0 ? 0 : 1;
            if (v.Y < 0.0) { sides[1] = 2; n = 2; }
            else if (v.Y > 0.0) { sides[1] = 3; n = 2; }
        }
        else sides[0] = v.Y >= 0.0 ? 3 : 2;
        double best = FltMax;
        int foot = 0;
        (double, (double, double), (double, double), (double, double), int, bool, int)? found = null;
        for (int k = 0; k < n; k++)
        {
            int side = sides[k];
            var (x0, y0, x1, y1) = side switch { 0 => (l, t, l, b), 1 => (r, t, r, b), 2 => (l, t, r, t), _ => (l, b, r, b) };
            (double X, double Y) dir = (F(x1 - x0), F(y1 - y0));
            for (int i = 0; i < 4; i++)
            {
                var p = pts[i];
                if (!PathIntersect(p, v, (x0, y0), dir, out var hit, out _)) continue;
                double dx = hit.X - p.X, dy = hit.Y - p.Y, d2 = dx * dx + dy * dy;
                bool ff = side == 3 && i < 2;
                if (ff ? d2 <= best : d2 < best)
                {
                    best = F(d2);
                    if (ff) foot = i;
                    found = (best, hit, (F(dx), F(dy)), dir, side, ff, foot);
                }
            }
        }
        return found;
    }

    /// <summary>Map::IsAgentPathBlockedByRectangle @00510280 (disasm): one point of the agent per cabin side it heads at
    /// (the sides chosen as in <see cref="CreaturePathBlockedByRect"/>): the left/right side tests the middle of the
    /// agent's left/right edge, the top/bottom side the middle of its top/bottom edge (w − 1, h − 1 wide). Nearest hit wins
    /// (strictly; squared distance unrounded against the stored float best).</summary>
    static (double D2, (double X, double Y) Point, (double X, double Y) Disp, (double X, double Y) Dir, int Side)?
        AgentPathBlockedByRect(double x, double y, double w, double h, (double X, double Y) v, double l, double r, double t, double b)
    {
        if (v.X == 0.0 && v.Y == 0.0) return null;
        double w1 = F(w - 1.0), h1 = h - 1.0, hh = F(h1 * 0.5), wh = F(w1 * 0.5);
        Span<int> sides = stackalloc int[2];
        int n = 1;
        if (v.X != 0.0)
        {
            sides[0] = v.X < 0.0 ? 0 : 1;
            if (v.Y < 0.0) { sides[1] = 2; n = 2; }
            else if (v.Y > 0.0) { sides[1] = 3; n = 2; }
        }
        else sides[0] = v.Y >= 0.0 ? 3 : 2;
        double best = FltMax;
        (double, (double, double), (double, double), (double, double), int)? found = null;
        for (int k = 0; k < n; k++)
        {
            int side = sides[k];
            (double X, double Y) p = side switch
            {
                0 => (x, F(y + hh)), 1 => (F(x + w1), F(y + hh)), 2 => (F(x + wh), y), _ => (F(x + wh), F(y + h1)),
            };
            var (x0, y0, x1, y1) = side switch { 0 => (l, t, l, b), 1 => (r, t, r, b), 2 => (l, t, r, t), _ => (l, b, r, b) };
            (double X, double Y) dir = (F(x1 - x0), F(y1 - y0));
            if (!PathIntersect(p, v, (x0, y0), dir, out var hit, out _)) continue;
            double dx = hit.X - p.X, dy = hit.Y - p.Y, d2 = dx * dx + dy * dy;
            if (d2 < best)
            {
                best = F(d2);
                found = (best, hit, (F(dx), F(dy)), dir, side);
            }
        }
        return found;
    }

    /// <summary>One tick of Map::MoveAgentInsideRectangle @00512230 (disasm), from Agent::HandleMovementWhenInVehicle
    /// @00490730 while the passenger moves (+0xC10 = 0): the agent (top left <paramref name="pos"/>, core size) inside the
    /// cabin, always tested (no attr 64 test). Without physics a hit reflects. With physics (attr 128): gravity and AERO
    /// while not sliding; a collision, or a near touch on a side other than the bottom, reflects with ELAS (and with ELAS
    /// 0, FRIC, the velocity zeroed under 0.5 in both axes, no stop); a near touch (under 1e-4 squared) on the bottom
    /// slides along it, no message: CalculateSlideAccelerationAndSlideVelocity's velocity times FRIC, a stop under 0.5 in
    /// both axes; while sliding the path is v·t with no gravity. Nine retries, then a stop.</summary>
    public static AgentRectMove MoveAgentInRect(ref (double X, double Y) pos, ref (double X, double Y) v, double w, double h,
        bool physics, double elas, double aerof, double fricf, double g, double l, double r, double t, double b)
    {
        var res = new AgentRectMove();
        double elapsed = 0.0, tt = 1.0;
        bool sliding = false;
        int tries = 9;
        while (true)
        {
            (double X, double Y) nv, acc, path;
            if (!physics || sliding) { nv = v; acc = (0.0, 0.0); path = (F(tt * v.X), F(tt * v.Y)); }
            else
            {
                nv = (F(v.X * aerof), F(F(tt * g + v.Y) * aerof));
                acc = (0.0, g);
                path = (F((nv.X + v.X) * 0.5 * tt), F(F(F(nv.Y + v.Y) * 0.5) * tt));
            }
            var hit = AgentPathBlockedByRect(pos.X, pos.Y, w, h, path, l, r, t, b);
            if (hit == null)
            {
                pos = (F(path.X + pos.X), F(path.Y + pos.Y));
                v = nv;
                return res;
            }
            var (d2, point, disp, dir, side) = hit.Value;
            pos = (F(disp.X + pos.X), F(disp.Y + pos.Y));
            bool collided = EpsDist2 <= d2;
            (double X, double Y) vc;
            double dt;
            if (collided) (vc, dt) = CollisionVelocity(v, acc, path, disp);
            else { vc = v; dt = 0.0; }
            if (!physics)
            {
                res.Hit = true; res.Wall = side; res.Vc = vc;
                double f = (dir.Y * vc.Y + dir.X * vc.X) * 2.0 / (dir.Y * dir.Y + dir.X * dir.X);
                v = (F(f * dir.X - vc.X), F(dir.Y * f - vc.Y));
            }
            else if (collided || side != 3)
            {
                res.Hit = true; res.Wall = side; res.Vc = vc;
                double f = (dir.Y * vc.Y + dir.X * vc.X) * 2.0 / (dir.Y * dir.Y + dir.X * dir.X);
                double rx = F(dir.X * f - vc.X), ry = f * dir.Y - vc.Y;
                var (px, py) = point;
                double a = px - vc.X;
                double l64 = F(py - vc.Y);
                double ld0 = F(py + ry);
                double xmid = ((px + rx) - a) * 0.5 + a;
                double l98 = F(F(F(ld0 - l64) * 0.5) + l64);
                double ome = F(1.0 - elas);
                v = (F((px - xmid) * ome + rx), F(ry + F(F(py - l98) * ome)));
                if (elas == 0.0)
                {
                    double fx = v.X * fricf;
                    v = (F(fx), F(v.Y * fricf));
                    if (Math.Abs(fx) < 0.5 && Math.Abs(v.Y) < 0.5) { v = (0.0, 0.0); return res; }
                }
                sliding = false;
            }
            else
            {
                sliding = true;
                var sv = Slide(vc, dir, (0.0, g)).vel;
                double fx = fricf * sv.X;
                v = (F(fx), F(fricf * sv.Y));
                if (Math.Abs(fx) < 0.5 && Math.Abs(v.Y) < 0.5) { v = (0.0, 0.0); res.Stop = true; return res; }
            }
            elapsed = F(dt + elapsed);
            tt = F(1.0 - elapsed);
            if (tt <= 0.0) return res;
            if (--tries < 0) { v = (0.0, 0.0); res.Stop = true; return res; }
        }
    }

    /// <summary>One tick of Map::MoveCreatureInsideRectangle @00512690 (disasm), from
    /// SkeletalCreature::HandleMovementWhenInVehicle @00429360 while the creature falls (+0xC10 = 0) in a vehicle: as
    /// <see cref="MoveCreature"/> but against the cabin (CABN + the vehicle's position: <paramref name="l"/>,
    /// <paramref name="r"/>, <paramref name="t"/>, <paramref name="b"/>), always tested (no attr 64/perm test), and with
    /// its own roundings: the path's x and the reflection's x stay unrounded, the reflection factor is rounded. DS's
    /// near-hit test is the other way round from the room system's (@005127F5): a hit nearer than 1e-4 (squared) gets
    /// CalculateCollisionVelocityAndElapsedTime, any other keeps the velocity and elapses nothing.</summary>
    public static CreatureMove MoveCreatureInRect(ref (double X, double Y) pos, (double X, double Y) fa, (double X, double Y) fb,
        double top, ref (double X, double Y) v, bool physics, double elas, double aerof, double g,
        double l, double r, double t, double b)
    {
        var res = new CreatureMove();
        double elapsed = 0.0, tt = 1.0;
        int tries = 9;
        while (true)
        {
            (double X, double Y) nv, acc, path;
            if (!physics) { nv = v; acc = (0.0, 0.0); path = (F(tt * v.X), F(tt * v.Y)); }
            else
            {
                nv = (F(v.X * aerof), F(F(tt * g + v.Y) * aerof));
                acc = (0.0, g);
                path = (F((nv.X + v.X) * 0.5 * tt), F(F(F(nv.Y + v.Y) * 0.5) * tt));
            }
            var hit = CreaturePathBlockedByRect(fa, fb, top, path, l, r, t, b);
            if (hit == null)
            {
                pos = (F(path.X + pos.X), F(path.Y + pos.Y));
                v = nv;
                return res;
            }
            var (d2, point, disp, dir, side, floorFoot, foot) = hit.Value;
            res.Hit = true; res.Wall = side;
            double dt;
            (double X, double Y) vc;
            if (d2 < EpsDist2) (vc, dt) = CollisionVelocity(v, acc, path, disp);
            else { vc = v; dt = 0.0; }
            res.Vc = vc;
            pos = (F(disp.X + pos.X), F(disp.Y + pos.Y));
            fa = (F(fa.X + disp.X), F(fa.Y + disp.Y));
            fb = (F(fb.X + disp.X), F(fb.Y + disp.Y));
            top = F(disp.Y + top);
            if (physics && floorFoot)
            {
                pos = point;
                v = (0.0, 0.0);
                res.Landed = true; res.Foot = foot;
                return res;
            }
            double f = F((dir.Y * vc.Y + dir.X * vc.X) * 2.0 / (dir.Y * dir.Y + dir.X * dir.X));
            double rx = dir.X * f - vc.X, ry = F(dir.Y * f - vc.Y);
            if (!physics) v = (F(rx), ry);
            else
            {
                var (px, py) = point;
                double a = px - vc.X;
                double l4c = F(py - vc.Y);
                double ld0 = F(py + ry);
                double xmid = ((rx + px) - a) * 0.5 + a;
                double l98 = F(F(F(ld0 - l4c) * 0.5) + l4c);
                double ome = F(1.0 - elas);
                v = (F((px - xmid) * ome + rx), F(F(F(py - l98) * ome) + ry));
            }
            elapsed = F(dt + elapsed);
            tt = F(1.0 - elapsed);
            if (tt <= 0.0) return res;
            if (--tries < 0) { v = (0.0, 0.0); return res; }
        }
    }
}
