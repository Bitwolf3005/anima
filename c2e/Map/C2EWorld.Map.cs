using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

public sealed partial class C2EWorld
{
    /// <summary>A C2E save's map (<see cref="SaveExport.Map"/>): its builder (taken as saved), the rooms and doors from that
    /// (<see cref="MapEditor.Sync"/>), then what the builder doesn't hold: each room's CA values, the CA rates and phase, the
    /// smell table, music and bounds; a creature starts at the middle of the top edge (a world file then overwrites the CA values).</summary>
    public void LoadMap(SavedMap map)
    {
        Rooms.Clear(); CaDoors.Clear();
        MetaroomBackground.Clear(); MapEditor.BackgroundSets.Clear();
        MapEditor.Builder = map.Builder;
        MapEditor.Sync();
        foreach (var r in Rooms)
        {
            var (ca, prev, prev2, input) = map.RoomCa[r.MapId];
            ca.CopyTo(r.Ca, 0); prev.CopyTo(r.CaPrev, 0); prev2.CopyTo(r.CaPrev2, 0);
            r.CaInput = input;
            (r.Light, r.Heat) = (r.Ca[1], r.Ca[2]);
            // a navigable CA's saved value (Room +d4) is the emission sum E; the room reads 1 - 1/(E + 1)
            for (int k = 0; k < 20; k++)
                if (Automata.IsNavigable(k)) { r.Emission[k] = r.Ca[k]; r.Ca[k] = Automata.RoomSmell(r.Ca[k]); }
        }
        // the music tracks: only a C2E save carries them (MapBuilder.Kept): rooms [music, xcc], metarooms [x20, x24, music, ...]
        MetaTrack.Clear(); RoomTrack.Clear();
        if (map.Builder.Kept is { } ds)
        {
            foreach (var (id, x) in ds.Rooms) if (x.Music.Length > 0) RoomTrack[id] = x.Music;
            foreach (var (id, x) in ds.Metarooms) if (x.Music.Length > 0) MetaTrack[id] = x.Music;
        }
        CaPhase0 = map.CaPhase;
        CaRates = new (float, float, float, float)[16 * 20];
        for (int t = 0; t < 16; t++)
            for (int c = 0; c < 20; c++)
            {
                var v = map.CaRates[t][c];
                CaRates[t * 20 + c] = (v[0], v[1], v[2], v[3]);
            }
        var bounds = map.Bounds;
        (MinX, MinY, Width, FloorY) = (bounds[0], bounds[1], bounds[2], bounds[3]);
        // terrarium only: the engine has no start point (Map/World::Read hold none; NEW: CREA and BORN don't place);
        // creatures placed without CAOS (WorldBuilder) and the out-of-rooms rescue use the top-edge middle
        (StartX, StartY) = ((MinX + Width) / 2, MinY);
    }

    /// <summary>Agent::GetRoomID @0048EDB0 (vtable +0x50 of the +4 subobject: ROOM, HandleCA, Approach's own smell):
    /// in a vehicle (movement status 3) the vehicle's CABV (+0xCE8) when ≥ 0, unchecked (a CABV naming no room
    /// is no room to the map calls after it); else the room at the centre (vtable +0x44, <see cref="WorldMap.RoomOf"/>).</summary>
    public int AgentRoomId(Agent a)
    {
        if (a.Carrier != 0 && Get(a.Carrier) is Agent v && v.Vehicle is Cabin cab && cab.Cabv >= 0) return cab.Cabv;
        return Map.RoomOf(a) is Room r ? WorldMap.CaosRoomId(r) : -1;
    }
    public Room? AgentRoom(Agent a) => AgentRoomId(a) is int id and >= 0 ? Map.RoomByCaosId(id) : null;

    /// <summary>The world's one map (DS Map): rooms, doors, metarooms, size, bounds and the room grid. Never replaced;
    /// <see cref="RebuildMap"/> re-indexes it whenever the rooms change.</summary>
    public readonly WorldMap Map = new();
    /// <summary>Forwards to <see cref="Map"/>.</summary>
    public List<Room> Rooms => Map.Rooms;
    public List<CaDoor> CaDoors => Map.CaDoors;
    public List<(int Id, float X0, float Y0, float X1, float Y1)> Metarooms => Map.Metarooms;
    public double MinX { get => Map.Left; set => Map.Left = value; }
    public double MinY { get => Map.Top; set => Map.Top = value; }
    public double Width { get => Map.Right; set => Map.Right = value; }
    public double FloorY { get => Map.Bottom; set => Map.Bottom = value; }

    /// <summary>Re-indexes <see cref="Map"/> from the builder or the map document after the rooms change (<see cref="LoadMap"/>,
    /// <see cref="MapEditor.Sync"/>, MAPK).</summary>
    internal void RebuildMap()
    {
        if (MapEditor.Builder is { } b) Map.Index(b);
        else Map.ClearIndex();
    }

    /// <summary>Map +0x3EA4, the current metaroom (Map::SetCurrentMetaRoom @00514C10; saved by Map::Write).</summary>
    public int CurrentMetaroom;
}
