using System.Text.Json;

namespace Anima.C2E.Map;

/// <summary>DS's Map, owned by the world for its whole life: rooms, their doors and links, metarooms, the map's size and
/// bounds, and the engine's grid of cells (each cell lists the rooms that overlap it). <see cref="C2EWorld.LoadMap"/> and
/// <see cref="MapEditor"/> fill the rooms; <see cref="Index(MapBuilder)"/> then key them
/// by map id and copy the grid.</summary>
public sealed partial class WorldMap
{
    /// <summary>The map's size (Map +0x4208/+0x420C, MAPW/MAPH) and the grid's cell, from the map document or builder at
    /// the last index.</summary>
    public double Width, Height, Cell;
    public int Gw, Gh;
    public List<int>[] Grid = Array.Empty<List<int>>();
    /// <summary>The rooms in map order; <see cref="Room.Id"/> is the index here.</summary>
    public readonly List<Room> Rooms = new();
    /// <summary>The same rooms keyed by <see cref="Room.MapId"/> (rebuilt by each index).</summary>
    public readonly Dictionary<int, Room> ByMapId = new();
    /// <summary>The CA doors (and links) the soil and smells pass through.</summary>
    public readonly List<CaDoor> CaDoors = new();
    /// <summary>The metaroom rectangles in the map's id list order (+0x41C8), for Map::GetMetaRoomIDForPoint.</summary>
    public readonly List<(int Id, float X0, float Y0, float X1, float Y1)> Metarooms = new();
    /// <summary>The rooms' bounds: left and top edge, right edge and floor (the world's MinX, MinY, Width, FloorY).</summary>
    public double Left, Top, Right = 2400, Bottom = 600;
    /// <summary>The map JSON has the rooms' floor/ceiling door lists (fd/cd; older exports such as the
    /// norn-clear-ca fixtures don't), which <see cref="RoomIdAt"/> needs.</summary>
    public bool HasDoorLists;

    /// <summary>Ours: the nearest floor line at <paramref name="x"/>, at or below <paramref name="y"/> - 1,
    /// whose perm is below <paramref name="perm"/>: the engine's "solid if door perm &lt; agent perm"
    /// (Map::IsAgentPathBlockedByRoom @00510980). So a fall goes through floors of equal or higher perm: the HLM's drop over
    /// door 151 (perm 100), and live perm 1/49/50 agents fall through the perm-50 lift-stop
    /// floor door 161 with the cabin away, while perm 51/100 agents stay on it. Norns the same (live: a perm-50
    /// norn falls through 161, a perm-100 one, the hatch script's value, stands on it). Null if none.</summary>
    public double? BlockingFloorBelow(double x, double y, int perm)
    {
        double? best = null;
        foreach (var r in ByMapId.Values)
        {
            if (x < r.X0 || x >= r.X1) continue;
            foreach (var d in r.Floor)
            {
                if (d.Perm >= perm || x < d.X0 || x > d.X1) continue;
                double fy = d.X1 > d.X0 ? d.S.Y + (d.E.Y - d.S.Y) * (x - d.S.X) / (d.E.X - d.S.X) : d.Y0;
                if (fy >= y - 1 && (best == null || fy < best)) best = fy;
            }
        }
        return best;
    }

    /// <summary>No builder: no grid, no keyed rooms.</summary>
    public void ClearIndex()
    {
        (Width, Height, Cell, Gw, Gh, HasDoorLists) = (0, 0, 0, 0, 0, false);
        ByMapId.Clear();
        Grid = Array.Empty<List<int>>();
    }

    void KeyRooms()
    {
        ByMapId.Clear();
        foreach (var room in Rooms) ByMapId[room.MapId] = room;
    }

    /// <summary>Map::GetGridIndexesForPoint @0050DF90: below one cell → 0, from size − 1 (float) on → the last cell,
    /// else fistp(v / cell − 0.5).</summary>
    (int, int) GridIndex(double x, double y)
    {
        int One(double v, double size, int n)
        {
            if (v < Cell) return 0;
            if (v < PhysicsCore.F(size - 1.0)) return (int)Math.Round(v / Cell - 0.5);   // FISTP, round half to even
            return n - 1;
        }
        return (One(x, Width, Gw), One(y, Height, Gh));
    }

    /// <summary>Map::GetRoomsOverlappingRegion @0050E460: the rooms in the grid cells a box covers (x outer, y inner, each
    /// cell's list in order), each once (a stamp per room id).</summary>
    public List<Room> RoomsIn(double ax, double ay, double bx, double by)
    {
        var (gx0, gy0) = GridIndex(ax, ay);
        var (gx1, gy1) = GridIndex(bx, by);
        var outList = new List<Room>();
        for (int gx = gx0; gx <= gx1; gx++)
            for (int gy = gy0; gy <= gy1; gy++)
                foreach (int rid in Grid[gy * Gw + gx])
                {
                    var r = ByMapId[rid];
                    if (!outList.Contains(r)) outList.Add(r);
                }
        return outList;
    }

    /// <summary>Map::IsRegionInsideSameRoom @0050E3A0 over the rooms <see cref="RoomsIn"/> just listed: the first room
    /// holding the min corner decides; it must also hold the max corner and the two mixed corners. No room → false.</summary>
    public static bool RegionInsideSameRoom(List<Room> rooms, double x0, double y0, double x1, double y1)
    {
        foreach (var r in rooms)
            if (r.Inside(x0, y0)) return r.Inside(x1, y1) && r.Inside(x0, y1) && r.Inside(x1, y0);
        return false;
    }
}
