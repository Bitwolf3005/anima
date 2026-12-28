namespace Anima.C2E.Map;

/// <summary>The engine Map's lookups over its rooms: the room at a point, CAOS room ids, the floor under a point,
/// HIRP/LORP and GRID searches, metaroom extents, CA following.</summary>
public sealed partial class WorldMap
{
    /// <summary>The floor under a point: the room that holds it, or else the nearest room floor
    /// below it at that x; <see cref="Bottom"/> where there is none.</summary>
    public double FloorUnder(double x, double y)
    {
        Room? best = null;
        foreach (var r in Rooms)
        {
            if (x < r.X0 || x >= r.X1) continue;
            double f = r.FloorAt(x);
            if (f < y - 1 || (best != null && best.FloorAt(x) <= f)) continue;
            best = r;
        }
        return best?.FloorAt(x) ?? Bottom;
    }

    /// <summary>Where a creature lands (ours: the engine's physics takes a falling creature): the first floor
    /// below that it cannot pass, so it falls through permeable floor lines (the HLM drops a norn over door 151, perm
    /// 100); else <see cref="FloorUnder"/>.</summary>
    internal double CreatureFloor(double x, double y, int perm) =>
        BlockingFloorBelow(x, y, perm) is double f ? f : FloorUnder(x, y);

    /// <summary>GetRoomIDWithCA @0051C820 (Lowest) / @0051C5C0 (Highest), under HIRP/LORP: the room among <paramref name="r"/>'s
    /// candidates with the strictly lowest (highest) CA value, starting from r itself. Candidates: criteria 0 the left and right
    /// neighbour (Room +1e4/+1e8, -1 skipped), else the whole neighbour list (+c0), criteria 2 adding the other room of each of
    /// r's links (+1f8). Returns 0 for an invalid room, 3 if no candidate beats r, 1 if the winner came from the list before the
    /// link additions, else 2; <paramref name="found"/> is the winning room (CAOS id).</summary>
    public int RoomWithCa(int roomId, int ca, int criteria, bool highest, out int found)
    {
        found = 0;
        if (RoomByCaosId(roomId) is not { } r) return 0;
        var rooms = Rooms;
        var cands = new List<Room>();
        if (criteria == 0)
        {
            foreach (int n in new[] { IndexOfMapId(r.LeftN), IndexOfMapId(r.RightN) }) if (n >= 0) cands.Add(rooms[n]);
        }
        else foreach (int n in r.Neighbours) cands.Add(rooms[n]);
        int before = cands.Count;
        if (criteria == 2)
            foreach (int li in r.Links) { var l = CaDoors[li]; cands.Add(rooms[l.A == r.Id ? l.B : l.A]); }
        float Prop(Room x) => ca < 0 || ca >= 20 ? 0f : x.Ca[ca];   // navigable: Ca is the smell already
        Room best = r; float bv = Prop(r); int bi = -1;
        for (int i = 0; i < cands.Count; i++)
        {
            float v = Prop(cands[i]);
            if (highest ? bv < v : v < bv) { bv = v; best = cands[i]; bi = i; }
        }
        found = CaosRoomId(best);
        return best == r ? 3 : bi < before ? 1 : 2;
    }

    /// <summary>Map::SearchForAdjacentRoom @0050E540 under GRID: the room at (x, y), then among its side-<paramref name="dir"/>
    /// neighbours (0 left, 1 right, 2 up, 3 down; the lists at Room +0x90) the one whose extent covers the point on the other axis
    /// and starts lowest (strictly: the first of equals): left uses the ceiling-right y to the floor-right y, right the
    /// ceiling-left y to the floor-left y, up and down the ceiling-left x to the ceiling-right x. -1 if no room holds the
    /// point or nothing qualifies (any other dir, or a map without side lists, finds nothing). Returns the CAOS room id.</summary>
    public int AdjacentRoom(float x, float y, int dir)
    {
        if (RoomAt(x, y) is not { } r) return -1;
        int best = -1; float min = float.MaxValue;
        if (dir is < 0 or > 3 || r.SideNeighbours is not { } sl) return -1;
        foreach (int i in sl[dir])
        {
            var n = Rooms[i];
            float v = dir >= 2 ? (float)n.Cl.X : dir == 0 ? (float)n.Cr.Y : (float)n.Cl.Y;
            bool inside = dir >= 2 ? v <= x && x <= (float)n.Cr.X
                        : dir == 0 ? v <= y && y <= (float)n.Fr.Y
                        : v <= y && y <= (float)n.Fl.Y;
            if (inside && v < min) { min = v; best = CaosRoomId(n); }
        }
        return best;
    }

    /// <summary>The room at a point. A DS map: Map::GetRoomIDForPoint @00515F10 (<see cref="RoomIdAtMapId"/>), which the
    /// engine uses for every point lookup (Agent::GetRoomID @0048EDB0 = ROOM and emitters, the creature's head room,
    /// SensoryFaculty, GRAP); box maps and older map exports without door lists: the first room whose
    /// half-open box holds it.</summary>
    public Room? RoomAt(double x, double y)
    {
        if (HasDoorLists) { int id = RoomIdAtMapId((float)x, (float)y); return id >= 0 ? Rooms[id] : null; }
        foreach (var r in Rooms) if (r.Contains(x, y)) return r;
        return null;
    }
    public Room? RoomOf(Agent a) => RoomAt(a.CentreX, a.CentreY);

    /// <summary>The room id CAOS sees (ROOM, GRAP, RTYP, PROP, ALTR, LINK, DOOR): DS's own map id on a DS map (scripts
    /// keep these in OV vars, which saves carry), the list index on a box map.</summary>
    public static int CaosRoomId(Room r) => r.MapId >= 0 ? r.MapId : r.Id;
    Dictionary<int, Room>? roomByCaosId;
    /// <summary>The room with CAOS id <paramref name="id"/> (see <see cref="CaosRoomId"/>), or null.</summary>
    public Room? RoomByCaosId(int id)
    {
        var rooms = Rooms;
        if (roomByCaosId == null || roomByCaosId.Count != rooms.Count || rooms.Count > 0 && !ReferenceEquals(roomByCaosId.GetValueOrDefault(CaosRoomId(rooms[0])), rooms[0]))
            roomByCaosId = rooms.ToDictionary(CaosRoomId);
        return roomByCaosId.GetValueOrDefault(id);
    }

    /// <summary>GRAP on a DS map: Map::GetRoomIDForPoint (<see cref="RoomIdAt"/>), its DS room id turned
    /// into ours (the index in <see cref="Rooms"/>); -1 in no room.</summary>
    public int RoomIdAtMapId(float x, float y)
    {
        int ds = RoomIdAt(x, y);
        return ds < 0 ? -1 : IndexOfMapId(ds);
    }

    /// <summary>A DS room id (e.g. <see cref="Room.LeftN"/>) as the index in <see cref="Rooms"/>; -1 for none or a
    /// room outside the map's cut.</summary>
    public int IndexOfMapId(int mapId)
    {
        if (mapId < 0) return -1;
        return ByMapId.TryGetValue(mapId, out var r) ? r.Id : -1;
    }

    /// <summary>Map::GetMetaRoomIDForPoint @00515E40: false outside 0 ≤ x &lt; width, 0 ≤ y &lt; height; else the
    /// first metaroom whose rectangle holds the point (edges included), or -1.</summary>
    public bool MetaRoomIdAt(float x, float y, out int id)
    {
        id = -1;
        if (!(0 <= x && x < Width && 0 <= y && y < Height)) return false;
        foreach (var m in Metarooms)
            if (m.X0 <= x && m.Y0 <= y && x <= m.X1 && y <= m.Y1) { id = m.Id; break; }
        return true;
    }

    /// <summary>Map::GetMetaRoomLocation @00516080: ROUND of the top-left and size (+0x20/+0x24 = hi - lo + 1).</summary>
    public bool MetaRoomLocation(int id, out int x, out int y, out int w_, out int h)
    {
        (x, y, w_, h) = (0, 0, 0, 0);
        foreach (var m in Metarooms)
            if (m.Id == id)
            {
                (x, y) = ((int)MathF.Round(m.X0), (int)MathF.Round(m.Y0));
                (w_, h) = ((int)MathF.Round(m.X1 - m.X0 + 1), (int)MathF.Round(m.Y1 - m.Y0 + 1));
                return true;
            }
        return false;
    }

    /// <summary>Map::WhichDirectionToFollowCA @0051A860 on a DS map. Candidates, in this order: each of
    /// the room's links' far room (a link to the left or right neighbour only if no open door joins
    /// its two rooms), then the left neighbour (Room +1e4) and the right one (+1e8) if the door to it
    /// is open. The pick is the strictly highest value of CA <paramref name="ca"/> (lowest with
    /// <paramref name="toward"/> false), starting from the room's own. 0: none; 7 or 8: the left or
    /// right neighbour through an open door; 1: the neighbour by a link without a door; a link room
    /// in another metaroom 2, in the same one 1 if its centre is more than 500 px away, else by
    /// direction (dx + 2dy and dx - 2dy): 3 up, 4 down, 5 left, 6 right. APPR: only 7 and 8 walk;
    /// every other direction gives stimulus 48 + direction.</summary>
    public int FollowCa(Room r, int ca, bool toward)
    {
        var cands = new List<int>();
        int ln = IndexOfMapId(r.LeftN), rn = IndexOfMapId(r.RightN);          // indices into Rooms, as CaDoors hold them
        foreach (int li in r.Links)
        {
            var l = CaDoors[li];
            if (l.A == ln || l.B == rn) { if (DoorPerm(l.A, l.B) == 0) cands.Add(l.B == r.Id ? l.A : l.B); }
            else cands.Add(l.B != r.Id ? l.B : l.A);
        }
        int lp = ln >= 0 ? DoorPerm(r.Id, ln) : 0, rp = rn >= 0 ? DoorPerm(r.Id, rn) : 0;
        if (ln >= 0 && lp != 0) cands.Add(ln);
        if (rn >= 0 && rp != 0) cands.Add(rn);
        float best = r.Ca[ca];
        int bi = r.Id;
        foreach (int i in cands)
        {
            float v = Rooms[i].Ca[ca];
            if (toward ? v > best : v < best) { best = v; bi = i; }
        }
        if (bi == r.Id) return 0;
        if (bi == ln) return lp != 0 ? 7 : 1;
        if (bi == rn) return rp != 0 ? 8 : 1;
        var o = Rooms[bi];
        if (o.Metaroom != r.Metaroom) return 2;
        float dx = o.Cx - r.Cx, dy = o.Cy - r.Cy;
        if ((double)dy * dy + (double)dx * dx > 250000.0) return 1;
        float a = dx + dy + dy, bb = dx - (dy + dy);
        return a <= 0 ? (bb <= 0 ? 5 : 3) : (bb <= 0 ? 4 : 6);
    }

    /// <summary>Map::GetDoorPermiability @00516A70: the permeability (Door +8) of the first door in room
    /// a's own list (Room +0x54) with two rooms (+0xc == 2) joining a and b (GetDoorBetweenRooms
    /// @00518120), else false, and FollowCa's callers keep their 0. No DS pair has two doors (342
    /// doors, 176 pairs), so the list order never matters there.</summary>
    internal int DoorPerm(int a, int b)
    {
        foreach (var d in Rooms[a].Doors)
            if (Room.IsTwoRoom(d) && (d.A == a && d.B == b || d.A == b && d.B == a)) return d.Perm;
        return 0;
    }
}
