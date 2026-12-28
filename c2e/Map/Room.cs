namespace Anima.C2E.Map;

/// <summary>A room (DS Room): a box with vertical sides at X0 and X1, a sloping floor and ceiling, a type (8 and 9 are
/// water), the 20 cellular automata (CAOS PROP: the smells, light and heat) and the door lists agents move by. One object
/// serves the CA update (<see cref="C2EWorld.Rooms"/>, by index <see cref="Id"/>) and the room system
/// (<see cref="WorldMap.ByMapId"/>, by <see cref="MapId"/>), and is what <see cref="MapBuilder"/> builds.</summary>
public sealed class Room
{
    public int Id;
    public string Name = "";
    /// <summary>The engine's floats (Map::AddRoom @00515310): the left and right sides, the corners' y (top-left, top-right,
    /// bottom-left, bottom-right) and the box (+0x2c..: x from the sides, y min/max). The movement code reads them as doubles.</summary>
    public float Xl, Xr, Ytl, Ytr, Ybl, Ybr, BoxX0, BoxY0, BoxX1, BoxY1;
    public double X0 => BoxX0;
    public double X1 => BoxX1;
    public double Y0 => BoxY0;
    public double Y1 => BoxY1;
    public int Type;
    public readonly float[] Ca = new float[20];
    /// <summary>Room +0x124 / +0x174: the CA values before the last and the second-last Map::UpdateCurrentCAProperty of
    /// each channel (shifted there; zero from Map::AddRoom; saved by Room::Write after +0xD4, per channel). Read by nothing.</summary>
    public readonly float[] CaPrev = new float[20], CaPrev2 = new float[20];
    /// <summary>The smells' emission sum E (not saved: rebuilt every tick).</summary>
    public readonly float[] Emission = new float[20];
    /// <summary>Light (CA 1) and heat (CA 2) are fixed per room.</summary>
    public float Light, Heat;
    /// <summary>The room's id in the map (the CAOS room id).</summary>
    public int MapId = -1;
    /// <summary>Floor and ceiling corners: vertical sides at <see cref="Xl"/> and <see cref="Xr"/>, a sloping floor and ceiling.</summary>
    public (double X, double Y) Fl => (Xl, Ybl);
    public (double X, double Y) Fr => (Xr, Ybr);
    public (double X, double Y) Cl => (Xl, Ytl);
    public (double X, double Y) Cr => (Xr, Ytr);
    /// <summary>Room +1d0, the perimeter the CA door weights divide by.</summary>
    public float Perimeter;
    /// <summary>Room +1c8, what agents put into the CA being updated next (Map::IncreaseCAInput),
    /// and +1cc, the sum of the room's CA door and link weights (a DS map's own value).</summary>
    public float CaInput, WSum;
    /// <summary>A DS map's smell walk (Map::AlterCAEmission @0051BAB0): the room through the left door
    /// (Room +1ec, its first room) and the right door (+1f0, its second room) with their
    /// permeabilities (-1 for none), and the room's own links (+1f8), as indices into CaDoors.</summary>
    public int LeftRoom = -1, LeftPerm, RightRoom = -1, RightPerm;
    public int[] Links = Array.Empty<int>();
    /// <summary>A DS map: the left and right neighbour (Room +1e4, +1e8: map room ids as DS keeps them, -1 none),
    /// the centre (+3c) and the metaroom, for Map::WhichDirectionToFollowCA @0051A860.</summary>
    public int LeftN = -1, RightN = -1, Metaroom = -1;
    public float Cx, Cy;
    /// <summary>A DS map: the room's whole neighbour list (Room +0xC0, in AddRoomEdge's order, duplicates possible; terrarium
    /// indices, rooms outside the cut dropped), for Map::GetNeighbours mode 4 @005168F0.</summary>
    public int[] Neighbours = Array.Empty<int>();
    /// <summary>A DS map: the per-side neighbour lists (Room +0x90, 12 bytes each: left, right, up, down), terrarium indices,
    /// for Map::GetNeighbours modes 0-3 (GRID). Null when the map file has none.</summary>
    public int[][]? SideNeighbours;
    public double FloorAt(double x) => Fl.Y + (Fr.Y - Fl.Y) / (Fr.X - Fl.X) * (x - Fl.X);
    public double CeilingAt(double x) => Cl.Y + (Cr.Y - Cl.Y) / (Cr.X - Cl.X) * (x - Cl.X);
    public bool Contains(double x, double y) => x >= X0 && x < X1 && y >= CeilingAt(x) && y < FloorAt(x);

    /// <summary>Room +0x54: every door of the room, walls included (<see cref="MapBuilder"/> fills it).
    /// The two-room ones (+0xc == 2, <see cref="IsTwoRoom"/>) are the same objects as in
    /// <see cref="C2EWorld.CaDoors"/>: what Map::GetDoorBetweenRooms @00518120 and the CA weights walk, in this order.</summary>
    public readonly List<Door> Doors = new();
    /// <summary>Room +60..+84: the floor, ceiling, left and right door lists (a DS map only).</summary>
    public readonly List<Door> Floor = new(), Ceiling = new(), Left = new(), Right = new();
    /// <summary>The lowest perm of the room's doors (100 with none).</summary>
    public int MinPerm = 100;
    /// <summary>Room +0xC0 / +0x90: the builder's neighbour lists as map ids (all, then left, right, up, down);
    /// <see cref="Neighbours"/> and <see cref="SideNeighbours"/> are the same as terrarium indices.</summary>
    public readonly List<int> Nb = new();
    public readonly List<int>[] Side = { new(), new(), new(), new() };
    /// <summary>Room +1ec / +1f0: the left and right door (CalcNeighbour), null for none.</summary>
    public Door? LDoor, RDoor;

    /// <summary>A door joining two rooms (Door +0xc == 2), not a wall.</summary>
    public static bool IsTwoRoom(Door d) => d.A >= 0 && d.B >= 0;

    /// <summary>IsPointInsideRoom: strictly, 0.5 px inside every side.</summary>
    public bool Inside(double x, double y)
    {
        if (!(PhysicsCore.F(X0 + 0.5) < x && x < PhysicsCore.F(X1 - 0.5))) return false;
        double cy = (Cr.Y - Cl.Y) / (Cr.X - Cl.X) * (x - Cl.X) + Cl.Y;
        if (!(cy - PhysicsCore.EpsDist2 < y && PhysicsCore.F(y - cy) > 0.5)) return false;
        double fy = (Fr.Y - Fl.Y) / (Fr.X - Fl.X) * (x - Fl.X) + Fl.Y;
        return fy + PhysicsCore.EpsDist2 > y && PhysicsCore.F(fy - y) > 0.5;
    }
}
