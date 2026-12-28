using System.Text.Json;

namespace Anima.C2E.Map;

/// <summary>
/// The engine's map builder, ported from Map::AddRoom @00515310, AddRoomEdge @005173E0,
/// GetOverlapInformation @00516E40, IsPointOnLine @0050DDC0, Door::Door @00518070, AddRoomToGrid @00516B00 and
/// Calculate{RoomPermiabilityAndDoorage @00514D30, NeighbourInformationForRoom @005151D0, Floors @00514E90,
/// Ceilings @00514F60, LeftWalls @00515030, RightWalls @00515100}. Coordinates are floats as in the engine.
/// Sides: 0 left wall, 1 right wall, 2 ceiling, 3 floor; a door's orient is 0 for a wall, 1 for a floor/ceiling.
/// Door rooms (+0x10/+0x14): walls (left room, right room), floors/ceilings (upper room, lower room); -1 for none.
/// </summary>
public sealed partial class MapBuilder
{
    public readonly Dictionary<int, Room> Rooms = new();
    /// <summary>Map+0x41F0: every door, in the order they were committed.</summary>
    public readonly List<Door> AllDoors = new();
    readonly Dictionary<int, List<int>> _meta = new();
    /// <summary>A metaroom as Map::AddMetaRoom @00514830 stores it: x, y, width, height (right/bottom = +size-1) and background.</summary>
    public sealed record MetaInfo(float X, float Y, float W, float H, string Background)
    {
        public float Right => X + W - 1;
        public float Bottom => Y + H - 1;
    }
    public readonly SortedDictionary<int, MetaInfo> MetaInfos = new();
    /// <summary>Map+0x5B28 / +0x5B2C (BRMI): the first metaroom / room id tried; Map+0x3EA0 the metaroom high-water mark.</summary>
    public int MetaBase, RoomBase, HighWater = -1, MetaHigh = -1;
    /// <summary>Map+0x4214/+0x4218: the largest metaroom right / bottom edge so far.</summary>
    public float MaxRight = -1, MaxBottom = -1;                 // Map::Initialise
    /// <summary>Map+0x41C8 / +0x3E90: the metaroom / room ids in the order they were added.</summary>
    public readonly List<int> MetaOrder = new(), RoomOrder = new();
    /// <summary>What only a C2E save keeps (Map +4, +0x3E9C, door +44/+48, music, ...), for a map loaded from one;
    /// <see cref="Document"/> writes it back as it is until a map command changes the map (<see cref="MapEditor.Sync"/> drops it).</summary>
    public MapSaveKept? Kept;
    public float Width, Height;
    public readonly float Cell;
    public int Gw, Gh;
    public List<int>[] Grid = Array.Empty<List<int>>();

    public MapBuilder(float width, float height, float cell = 200)
    {
        Cell = cell;
        BuildCache(width, height);
    }

    /// <summary>Map::BuildCache: the grid for the current dimensions, with every room put back in it.</summary>
    void BuildCache(float width, float height)
    {
        Width = width; Height = height;
        Gw = (int)Math.Ceiling(width / Cell); Gh = (int)Math.Ceiling(height / Cell);
        Grid = new List<int>[Gw * Gh];
        for (int i = 0; i < Grid.Length; i++) Grid[i] = new();
        foreach (var r in Rooms.Values.OrderBy(r => r.MapId)) AddRoomToGrid(r);
    }

    public bool HasMeta(int id) => _meta.ContainsKey(id);

    public void AddMetaRoom(int id) { if (!_meta.ContainsKey(id)) { _meta[id] = new(); MetaOrder.Add(id); } }
    /// <summary>A saved metaroom as it is (<see cref="SaveExport.Map"/>), in the save's order.</summary>
    internal void AddSavedMetaRoom(int id, MetaInfo info, List<int> rooms) { MetaOrder.Add(id); MetaInfos[id] = info; _meta[id] = rooms; }

    /// <summary>Map::AddMetaRoom @00514830: the first free id from MetaBase (id slot scan as AddRoom's); returns it.</summary>
    public int AddMetaRoom(int x, int y, int w, int h, string background)
    {
        int id = MetaBase;
        if (MetaHigh < id - 1) MetaHigh = id - 1;
        int hi = MetaHigh;
        bool found = false;
        for (; id < hi; id++) if (!_meta.ContainsKey(id)) { found = true; break; }
        if (!found) { id = hi + 1; MetaHigh = id; }
        var mi = new MetaInfo(x, y, w, h, background);
        _meta[id] = new(); MetaInfos[id] = mi; MetaOrder.Add(id);
        MaxRight = Math.Max(MaxRight, mi.Right); MaxBottom = Math.Max(MaxBottom, mi.Bottom);
        return id;
    }

    /// <summary>Map::RemoveMetaRoom @00514AA0 (DELM): false (nothing changed; run error 0x24) for no such metaroom or one that
    /// still has rooms. Then the high-water mark falls to the highest id left (-1 for none) and the map's right / bottom
    /// extents are rebuilt from the metarooms that remain.</summary>
    public bool RemoveMetaRoom(int id)
    {
        if (!_meta.TryGetValue(id, out var members) || members.Count > 0) return false;
        _meta.Remove(id); MetaInfos.Remove(id); MetaOrder.Remove(id);
        if (_meta.Count == 0) MetaHigh = -1;
        else if (id == MetaHigh)
            for (int i = id - 1; i >= 0; i--) if (_meta.ContainsKey(i)) { MetaHigh = i; break; }
        MaxRight = MaxBottom = -1;
        foreach (var mi in MetaInfos.Values) { MaxRight = Math.Max(MaxRight, mi.Right); MaxBottom = Math.Max(MaxBottom, mi.Bottom); }
        return true;
    }

    /// <summary>Map::RemoveRoom @00515850 (DELR): false (run error 0x23) for no such room. Each of its two-room doors becomes
    /// a one-room door of the room on the other side (perm 0, merged with that room's touching one-room doors by
    /// AmalgamateDoors @00517210); its one-room doors go. Links to it stay (Room::~Room only clears the room's own lists).
    /// The rooms that touched it recalculate their floors / ceilings / walls / neighbours and permeability.</summary>
    public bool RemoveRoom(int id)
    {
        if (!Rooms.TryGetValue(id, out var room)) return false;
        foreach (var d in room.Doors.ToList())
        {
            if (d.Count == 1) { AllDoors.Remove(d); continue; }
            int alt = d.RoomA == id ? d.RoomB : d.RoomA;                                  // GetAlternativeParent @00516E20
            var o = Rooms[alt];
            d.Count = 1;
            if (d.RoomA == id) { d.RoomA = -1; d.RoomB = alt; } else { d.RoomA = alt; d.RoomB = -1; }
            d.Perm = 0;
            o.Nb.Remove(id);
            foreach (var s in o.Side) if (s.Remove(id)) break;
            Amalgamate(o, d);
        }
        Rooms.Remove(id);
        _meta[room.Metaroom].Remove(id);
        RoomOrder.Remove(id);
        if (Rooms.Count == 0) HighWater = -1;
        else if (id == HighWater)
            for (int i = id - 1; i >= 0; i--) if (Rooms.ContainsKey(i)) { HighWater = i; break; }
        var (gx0, gy0) = GridIndex(room.BoxX0, room.BoxY0);               // RemoveRoomFromGrid @00516BF0
        var (gx1, gy1) = GridIndex(room.BoxX1, room.BoxY1);
        for (int gx = gx0; gx <= gx1; gx++)
            for (int gy = gy0; gy <= gy1; gy++)
                Grid[Gw * gy + gx].Remove(id);
        foreach (int n in room.Side[2].ToList()) if (Rooms.TryGetValue(n, out var r)) { CalcFloors(r); CalcPerm(r); }
        foreach (int n in room.Side[3].ToList()) if (Rooms.TryGetValue(n, out var r)) { CalcCeilings(r); CalcPerm(r); }
        foreach (int n in room.Side[0].ToList()) if (Rooms.TryGetValue(n, out var r)) { CalcNeighbour(r); CalcRight(r); CalcPerm(r); }
        foreach (int n in room.Side[1].ToList()) if (Rooms.TryGetValue(n, out var r)) { CalcNeighbour(r); CalcLeft(r); CalcPerm(r); }
        return true;
    }

    /// <summary>Map::AmalgamateDoors @00517210: the one-room doors of <paramref name="r"/> of the same orientation that
    /// continue <paramref name="d"/> (end to start) are merged into it and removed. Only start, end and vector change
    /// (the door's length and box keep the old values, as in the engine).</summary>
    void Amalgamate(Room r, Door d)
    {
        float sx = d.Sx, sy = d.Sy, ex = d.Ex, ey = d.Ey;
        bool any = false;
        foreach (var o in r.Doors.ToList())
        {
            if (o == d || o.Horizontal != d.Horizontal || o.Count != 1) continue;
            if (d.Horizontal == 0)
            {
                bool b = o.Ey == sy;
                if (b) { sx = o.Sx; sy = o.Sy; }
                if (o.Sy == ey) { ex = o.Ex; ey = o.Ey; }
                else if (!b) continue;
            }
            else if (d.Horizontal == 1)
            {
                bool b = o.Ex == sx;
                if (b) { sx = o.Sx; sy = o.Sy; }
                if (o.Sx == ex) { ex = o.Ex; ey = o.Ey; }
                else if (!b) continue;
            }
            else continue;
            any = true;
            r.Doors.Remove(o); AllDoors.Remove(o);
        }
        if (!any) return;
        (d.Sx, d.Sy, d.Ex, d.Ey) = (sx, sy, ex, ey);
        (d.Dx, d.Dy) = (ex - sx, ey - sy);
    }

    /// <summary>Map::SetIndexBases @00514D00: BRMI. False (unchanged) unless metaBase &lt; 200 and roomBase &lt; 2000.</summary>
    public bool SetIndexBases(int metaBase, int roomBase)
    {
        if (!(metaBase < 200 && roomBase < 2000)) return false;
        MetaBase = metaBase; RoomBase = roomBase; return true;
    }

    /// <summary>Map::SetMapDimensions @00515F80 (MAPD): both above 1 and beyond the metarooms' extent, else false.</summary>
    public bool SetMapDimensions(int w, int h)
    {
        if (!(w > 1 && h > 1 && w > MaxRight && h > MaxBottom)) return false;
        BuildCache(w, h); return true;
    }

    // ---- IsPointOnLine @0050DDC0 (a, b the line, dir its vector; the box test is half open in x) ----
    static bool IsPointOnLine(float px, float py, float ax, float ay, float bx, float by, float dx, float dy, float tol)
    {
        float lox = Math.Min(ax, bx), hix = Math.Max(ax, bx), loy = Math.Min(ay, by), hiy = Math.Max(ay, by);
        if (dx != 0)
        {
            if (!(px >= lox && px < hix)) return false;
            return Math.Abs((double)(float)(dy / dx) * (px - ax) + ay - py) <= tol;
        }
        if (px != ax) return false;
        return loy - tol <= py && py <= hiy + tol;
    }

    readonly struct Rec
    {
        public readonly float Sx, Sy, Ex, Ey; public readonly bool Overlap;
        public Rec(float sx, float sy, float ex, float ey, bool ov) { Sx = sx; Sy = sy; Ex = ex; Ey = ey; Overlap = ov; }
    }

    /// <summary>Map::GetOverlapInformation @00516E40: how the door D and the new edge p0..p1 lie on one line.
    /// Records alternate a piece of D covered by the edge (Overlap) and pieces of D left uncovered;
    /// <paramref name="ov"/> is the index of the covered one.</summary>
    static List<Rec> GetOverlap(Door d, float p0x, float p0y, float p1x, float p1y, out int ov)
    {
        ov = 0;
        var r = new List<Rec>();
        float ax = d.Sx, ay = d.Sy, bx = d.Ex, by = d.Ey;
        bool aEqP0 = ax == p0x && ay == p0y;
        bool bEqP1 = bx == p1x && by == p1y;
        bool aEqP1 = ax == p1x && ay == p1y;
        bool bEqP0 = bx == p0x && by == p0y;
        if (aEqP1 || bEqP0) return r;
        float qx = p1x - p0x, qy = p1y - p0y;
        bool p0On = IsPointOnLine(p0x, p0y, ax, ay, bx, by, d.Dx, d.Dy, 1f);
        bool p1On = IsPointOnLine(p1x, p1y, ax, ay, bx, by, d.Dx, d.Dy, 1f);
        bool aOnQ = IsPointOnLine(ax, ay, p0x, p0y, p1x, p1y, qx, qy, 1f);
        bool bOnQ = IsPointOnLine(bx, by, p0x, p0y, p1x, p1y, qx, qy, 1f);
        if (!aEqP0)
        {
            if (p0On)
            {
                r.Add(new Rec(ax, ay, p0x, p0y, false));
                if (bEqP1) r.Add(new Rec(p0x, p0y, bx, by, true));
                else if (p1On)
                {
                    r.Add(new Rec(p0x, p0y, p1x, p1y, true));
                    r.Add(new Rec(p1x, p1y, bx, by, false));
                }
                else if (bOnQ) r.Add(new Rec(p0x, p0y, bx, by, true));
                else { r.Clear(); return r; }
                ov = 1;
                return r;
            }
            if (aOnQ)
            {
                if (!bEqP1)
                {
                    if (p1On)
                    {
                        r.Add(new Rec(ax, ay, p1x, p1y, true));
                        r.Add(new Rec(p1x, p1y, bx, by, false));
                        ov = 0;
                        return r;
                    }
                    if (!bOnQ) return r;
                }
                r.Add(new Rec(ax, ay, bx, by, true));
                ov = 0;
                return r;
            }
            return r;
        }
        // the door starts where the edge starts
        if (bEqP1) { r.Add(new Rec(ax, ay, bx, by, true)); return r; }
        if (p1On)
        {
            r.Add(new Rec(p0x, p0y, p1x, p1y, true));
            r.Add(new Rec(p1x, p1y, bx, by, false));
            return r;
        }
        if (bOnQ) r.Add(new Rec(ax, ay, bx, by, true));
        return r;
    }

    /// <summary>Map::AddRoom @00515310. Returns the new room's id.</summary>
    public int AddRoom(int meta, int xl, int xr, int ytl, int ytr, int ybl, int ybr)
    {
        if (!_meta.TryGetValue(meta, out var members)) throw new InvalidOperationException("no such metaroom " + meta);
        int id = RoomBase;
        if (HighWater < id - 1) HighWater = id - 1;
        int hi = HighWater;
        bool found = false;
        for (; id < hi; id++) if (!Rooms.ContainsKey(id)) { found = true; break; }
        if (!found) { id = hi + 1; HighWater = id; }
        float x0 = xl, x1 = xr;
        var room = new Room { MapId = id, Metaroom = meta, Xl = x0, Xr = x1, Ytl = ytl, Ytr = ytr, Ybl = ybl, Ybr = ybr };
        AddRoomEdge(members, room, x0, ytl, x0, ybl, 0);
        AddRoomEdge(members, room, x1, ytr, x1, ybr, 1);
        AddRoomEdge(members, room, x0, ytl, x1, ytr, 2);
        AddRoomEdge(members, room, x0, ybl, x1, ybr, 3);
        room.Cx = (x1 + x0) * 0.5f;
        room.Cy = (float)((double)ybr + ybl + ytr + ytl) * 0.25f;
        room.BoxX0 = x0; room.BoxY0 = Math.Min(ytl, ytr);
        room.BoxX1 = x1; room.BoxY1 = Math.Max(ybl, ybr);
        Rooms[id] = room;
        members.Add(id);
        RoomOrder.Add(id);
        AddRoomToGrid(room);
        float bvx = x1 - x0, bvy = ybr - ybl, tvx = x1 - x0, tvy = ytr - ytl;
        // one rounding, at the store (FIADD, FIADD, FSTP @0051570B)
        room.Perimeter = (float)(Math.Sqrt((double)bvy * bvy + (double)bvx * bvx) + Math.Sqrt((double)tvy * tvy + (double)tvx * tvx)
                                 + ((double)ybl - ytl) + ((double)ybr - ytr));
        CalcPerm(room); CalcNeighbour(room); CalcFloors(room); CalcCeilings(room); CalcLeft(room); CalcRight(room);
        foreach (int n in room.Side[2].ToList()) { CalcFloors(Rooms[n]); CalcPerm(Rooms[n]); }       // +0xAC list (the lists are indexed by side here)
        foreach (int n in room.Side[3].ToList()) { CalcCeilings(Rooms[n]); CalcPerm(Rooms[n]); }
        foreach (int n in room.Side[0].ToList()) { CalcNeighbour(Rooms[n]); CalcRight(Rooms[n]); CalcPerm(Rooms[n]); }
        foreach (int n in room.Side[1].ToList()) { CalcNeighbour(Rooms[n]); CalcLeft(Rooms[n]); CalcPerm(Rooms[n]); }
        return id;
    }

    /// <summary>AddRoomEdge @005173E0: the new room's side <paramref name="side"/> (p0..p1) meets the one-room doors of the
    /// metaroom's other rooms; each overlap makes a two-room door, each uncovered stretch a one-room door.</summary>
    void AddRoomEdge(List<int> members, Room t, float p0x, float p0y, float p1x, float p1y, int side)
    {
        int orient = side < 2 ? 0 : 1;
        int opp = side switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };
        bool first02 = side == 0 || side == 2;
        var sorted = new List<Rec>();
        bool any = false;
        foreach (int rid in members)
        {
            var r = Rooms[rid];
            foreach (var d in r.Doors.ToList())
            {
                if (d.Count != 1) continue;
                var recs = GetOverlap(d, p0x, p0y, p1x, p1y, out int ov);
                if (recs.Count == 0) continue;
                any = true;
                var key = recs[ov];
                int at = sorted.Count;
                for (int k = 0; k < sorted.Count; k++)
                    if (orient == 1 ? key.Sx < sorted[k].Sx : key.Sy < sorted[k].Sy) { at = k; break; }
                sorted.Insert(at, key);
                for (int i = 0; i < recs.Count; i++)
                {
                    var rec = recs[i];
                    bool added = i > 0;
                    if (!rec.Overlap)
                    {
                        int a = first02 ? rid : -1, b = first02 ? -1 : rid;
                        if (added)
                        {
                            var nd = new Door(orient, 0, 1, a, b, rec.Sx, rec.Sy, rec.Ex, rec.Ey);
                            r.Doors.Add(nd); AllDoors.Add(nd);
                        }
                        else
                        {
                            d.RoomA = a; d.RoomB = b; d.Horizontal = orient; d.Perm = 0; d.Count = 1;
                            d.Set(rec.Sx, rec.Sy, rec.Ex, rec.Ey);
                        }
                    }
                    else
                    {
                        int a = first02 ? rid : t.MapId, b = first02 ? t.MapId : rid;
                        if (added)
                        {
                            var nd = new Door(orient, 100, 2, a, b, rec.Sx, rec.Sy, rec.Ex, rec.Ey);
                            t.Doors.Add(nd); r.Doors.Add(nd); AllDoors.Add(nd);
                        }
                        else
                        {
                            d.RoomA = a; d.RoomB = b; d.Horizontal = orient; d.Perm = 100; d.Count = 2;
                            d.Set(rec.Sx, rec.Sy, rec.Ex, rec.Ey);
                            t.Doors.Add(d);
                        }
                        t.Nb.Add(rid); t.Side[side].Add(rid);
                        r.Nb.Add(t.MapId); r.Side[opp].Add(t.MapId);
                    }
                }
            }
        }
        int ua = first02 ? -1 : t.MapId, ub = first02 ? t.MapId : -1;
        Door Add(float sx, float sy, float ex, float ey)
        {
            var nd = new Door(orient, 0, 1, ua, ub, sx, sy, ex, ey);
            t.Doors.Add(nd); AllDoors.Add(nd);
            return nd;
        }
        if (!any) { Add(p0x, p0y, p1x, p1y); return; }
        var f = sorted[0];
        if (orient == 0 ? p0y < f.Sy : p0x < f.Sx) Add(p0x, p0y, f.Sx, f.Sy);
        for (int k = 0; k + 1 < sorted.Count; k++)
        {
            var c = sorted[k]; var n = sorted[k + 1];
            if (orient == 0 ? c.Ey != n.Sy : c.Ex != n.Sx) Add(c.Ex, c.Ey, n.Sx, n.Sy);
        }
        var l = sorted[^1];
        if (orient == 0 ? p1y > l.Ey : p1x > l.Ex) Add(l.Ex, l.Ey, p1x, p1y);
    }

    // ---- Map::GetGridIndexesForPoint @0050DF90 ----
    (int, int) GridIndex(double x, double y)
    {
        int One(double v, double size, int n)
        {
            if (v < Cell) return 0;
            if (v < (float)(size - 1.0)) return (int)Math.Round(v / Cell - 0.5);
            return n - 1;
        }
        return (One(x, Width, Gw), One(y, Height, Gh));
    }

    void AddRoomToGrid(Room r)
    {
        var (gx0, gy0) = GridIndex(r.BoxX0, r.BoxY0);
        var (gx1, gy1) = GridIndex(r.BoxX1, r.BoxY1);
        for (int gx = gx0; gx <= gx1; gx++)
            for (int gy = gy0; gy <= gy1; gy++)
                Grid[Gw * gy + gx].Add(r.MapId);
    }

    void CalcPerm(Room r)
    {
        r.WSum = 0;
        int min = 100;
        foreach (var d in r.Doors)
        {
            min = Math.Min(min, d.Perm);
            double w = MapLinks.DoorWeight(d.Perm, d.Length);
            if (d.RoomA != -1) d.WA = (float)(w / Rooms[d.RoomA].Perimeter);
            if (d.RoomB != -1) d.WB = (float)(w / Rooms[d.RoomB].Perimeter);
            r.WSum += d.RoomA == r.MapId ? d.WA : d.WB;
        }
        r.MinPerm = min;
        foreach (var l in Links)                                      // a link's weight is the same shape (Link +14/+18)
        {
            double w = MapLinks.DoorWeight(l.Perm, l.Length);
            if (l.RoomA == r.MapId) l.WA = (float)(w / r.Perimeter);
            if (l.RoomB == r.MapId) l.WB = (float)(w / r.Perimeter);
            if (l.RoomA == r.MapId || l.RoomB == r.MapId) r.WSum += l.RoomA == r.MapId ? l.WA : l.WB;
        }
    }

    /// <summary>DOOR r1 r2 perm: every door joining the two rooms takes the perm, then both rooms' permeability and door
    /// weights are recalculated (CalculateRoomPermiabilityAndDoorage). Returns the number of doors changed.</summary>
    public int SetDoorPerm(int r1, int r2, int perm)
    {
        if (!Rooms.TryGetValue(r1, out var a) || !Rooms.TryGetValue(r2, out var b)) return 0;
        int n = 0;
        foreach (var d in a.Doors)
            if ((d.RoomA == r1 && d.RoomB == r2) || (d.RoomA == r2 && d.RoomB == r1)) { d.Perm = perm; n++; }
        if (n > 0) { CalcPerm(a); CalcPerm(b); }
        return n;
    }

    /// <summary>A Link (Map+0x41D4 list, also in both rooms' +0x1F4 lists): rooms A and B, perm, distance (0.25 x both
    /// rooms' left+right wall heights) and the weights CalcPerm gives each room.</summary>
    public readonly List<Link> Links = new();

    public Link? FindLink(int r1, int r2) => Links.FirstOrDefault(l => (l.RoomA == r1 && l.RoomB == r2) || (l.RoomA == r2 && l.RoomB == r1));

    /// <summary>LINK r1 r2 perm = Map::SetLinkPermiability @0051A300. False = the engine's run error 0x48 (perm outside
    /// 0..100, the same room twice, an invalid room). An existing link takes the perm; perm 0 removes it, taking its
    /// distance off both perimeters, and returns without recalculating. A new link adds its distance to both perimeters.</summary>
    public bool SetLink(int r1, int r2, int perm)
    {
        if (perm < 0 || perm > 100 || r1 == r2 || !Rooms.TryGetValue(r1, out var a) || !Rooms.TryGetValue(r2, out var b)) return false;
        float dist = ((a.Ybl - a.Ytl) + (a.Ybr - a.Ytr) + (b.Ybl - b.Ytl) + (b.Ybr - b.Ytr)) * 0.25f;
        var l = FindLink(r1, r2);
        if (l != null)
        {
            l.Perm = perm;
            if (perm == 0)
            {
                a.Perimeter -= dist; b.Perimeter -= dist;
                Links.Remove(l);
                return true;
            }
        }
        else
        {
            if (perm == 0) return true;
            Links.Add(new Link { RoomA = r1, RoomB = r2, Perm = perm, Length = dist });
            a.Perimeter += dist; b.Perimeter += dist;
        }
        CalcPerm(a); CalcPerm(b);
        return true;
    }

    void CalcNeighbour(Room r)
    {
        r.LDoor = r.RDoor = null;
        float bestR = float.MinValue, bestL = float.MinValue;   // local_8 (right), local_c (left)
        int ln = -1, rn = -1;
        foreach (var d in r.Doors)
        {
            if (d.Count != 2 || d.Horizontal != 0) continue;
            if (d.RoomA == r.MapId && bestR < d.Sy) { rn = d.RoomB; bestR = d.Sy; }
            if (d.RoomB == r.MapId && bestL < d.Sy) { ln = d.RoomA; bestL = d.Sy; }
            if (d.RoomA == r.MapId && r.Xr == Rooms[d.RoomB].Xl && r.Ybr == Rooms[d.RoomB].Ybl) r.RDoor = d;
            else if (d.RoomB == r.MapId && r.Xl == Rooms[d.RoomA].Xr && r.Ybl == Rooms[d.RoomA].Ybr) r.LDoor = d;
        }
        r.LeftN = ln; r.RightN = rn;
    }

    static void Collect(Room r, List<Door> into, int orient, bool useA)
    {
        into.Clear();
        foreach (var d in r.Doors)
            if (d.Horizontal == orient && (useA ? d.RoomA : d.RoomB) == r.MapId) into.Add(d);
    }
    void CalcFloors(Room r) => Collect(r, r.Floor, 1, true);
    void CalcCeilings(Room r) => Collect(r, r.Ceiling, 1, false);
    void CalcLeft(Room r) => Collect(r, r.Left, 0, false);
    void CalcRight(Room r) => Collect(r, r.Right, 0, true);

    static void CalcPermAll(MapBuilder mb, Room r) => mb.CalcPerm(r);
}
