namespace Anima.C2E.Map;

/// <summary>The map a bootstrap script is building (CAOS MAPK/MAPD/BRMI/ADDM/ADDR): the engine's own
/// fields stay the source of truth, <see cref="Sync"/> derives the world's CA rooms and <see cref="C2EWorld.Map"/>
/// from it. Also each metaroom's background set (ADDB/BKDS) and DELM/DELR.</summary>
public sealed class MapEditor(C2EWorld w)
{
    /// <summary>The world's map as the engine holds it (MAPK-built or loaded from a save); null before any map.</summary>
    public MapBuilder? Builder;
    /// <summary>Set by the map commands; <see cref="Sync"/> clears it.</summary>
    public bool Dirty;
    /// <summary>Each metaroom's background names (MetaRoom +0x34, a sorted set; ADDB adds, BKDS lists);
    /// <see cref="C2EWorld.MetaroomBackground"/> holds its current one (+0x48). A map from a file has only the
    /// current one on record.</summary>
    public readonly Dictionary<int, SortedSet<string>> BackgroundSets = new();

    /// <summary><see cref="Sync"/> if a map command left the builder ahead of the world.</summary>
    public void SyncIfDirty() { if (Dirty) Sync(); }

    /// <summary>The metaroom's background set (a loaded map's starts as just its current background), null for no such metaroom.</summary>
    public SortedSet<string>? BackgroundSet(int id)
    {
        SyncIfDirty();
        if (!w.Map.MetaRoomLocation(id, out _, out _, out _, out _)) return null;
        if (!BackgroundSets.TryGetValue(id, out var set))
        {
            set = new SortedSet<string>(StringComparer.Ordinal);
            if (w.MetaroomBackground.TryGetValue(id, out var cur)) set.Add(cur);
            BackgroundSets[id] = set;
        }
        return set;
    }

    /// <summary>DELM / DELR: the engine's Map::RemoveMetaRoom / RemoveRoom on the builder's map; false = its run error.</summary>
    public bool RemoveMetaroom(int id)
    {
        SyncIfDirty();
        if (Builder is not { } mb || !mb.RemoveMetaRoom(id)) return false;
        mb.Kept = null;
        w.MetaroomBackground.Remove(id); BackgroundSets.Remove(id); w.MetaTrack.Remove(id);
        if (w.CurrentMetaroom == id) w.CurrentMetaroom = -1;
        Sync();
        return true;
    }

    public bool RemoveRoom(int id)
    {
        SyncIfDirty();
        if (Builder is not { } mb || !mb.RemoveRoom(id)) return false;
        mb.Kept = null;
        w.RoomTrack.Remove(id);
        Sync();
        return true;
    }

    /// <summary>MAPK (Map::Reset): an empty map the commands then fill. The loaded map's rooms and CA doors go too.</summary>
    public void Reset()
    {
        Builder = new MapBuilder(1, 1);
        Dirty = true;
        w.Rooms.Clear(); w.CaDoors.Clear(); w.Metarooms.Clear(); w.MetaroomBackground.Clear(); BackgroundSets.Clear();
        w.MetaTrack.Clear(); w.RoomTrack.Clear();
        w.CaRates = new (float, float, float, float)[16 * 20];   // Map::Initialise: every rate 0
        w.RebuildMap();
    }

    /// <summary>The map every new world has before its bootstrap (World::Init @0051D940): 8000 x 8000, metaroom 0 with
    /// four rooms, door 1-3 shut, grid 200. DS's !map.cos adds to it.</summary>
    /// <param name="background">user.cfg "Default Background", else "GreatOutdoors".</param>
    public void NewWorld(string background)
    {
        Reset();
        var mb = Builder!;
        mb.SetMapDimensions(8000, 8000);
        int meta = mb.AddMetaRoom(0, 0, 800, 600, background);
        mb.AddRoom(meta, 0, 200, 0, 0, 100, 300);
        mb.AddRoom(meta, 200, 400, 0, 0, 300, 200);
        mb.AddRoom(meta, 0, 200, 100, 300, 500, 500);
        mb.AddRoom(meta, 200, 400, 300, 200, 500, 500);
        mb.SetDoorPerm(1, 3, 0);
        w.CurrentMetaroom = meta;
        Sync();
    }

    /// <summary>Re-indexes the world's <see cref="C2EWorld.Rooms"/>, <see cref="C2EWorld.CaDoors"/>, the metaroom list
    /// and <see cref="C2EWorld.Map"/> from the builder, whose rooms, doors and links they are (one object each, as in DS):
    /// world indices, the CA order and the index-based neighbour lists. A room that stays keeps its CA values.</summary>
    public void Sync()
    {
        if (Builder is not { } mb) return;
        if (Dirty) mb.Kept = null;                                     // a map command changed it: no longer the save's map
        Dirty = false;
        var rooms = w.Rooms; var caDoors = w.CaDoors;
        rooms.Clear(); caDoors.Clear();
        var index = new Dictionary<int, int>();
        foreach (var r in mb.Rooms.Values.OrderBy(r => r.MapId))   // the builder's rooms are the world's (CA values stay)
        {
            r.Id = rooms.Count;
            if (r.Name.Length == 0) r.Name = $"room {r.MapId}";
            index[r.MapId] = r.Id;
            rooms.Add(r);
        }
        var linkPos = new Dictionary<Link, int>(ReferenceEqualityComparer.Instance);
        foreach (var l in mb.Links)                                   // links first, then doors (the CA's summing order)
        {
            (l.A, l.B) = (-1, -1);
            if (!index.ContainsKey(l.RoomA) || !index.ContainsKey(l.RoomB)) continue;   // a link to a removed room (DELR leaves it)
            (l.A, l.B) = (index[l.RoomA], index[l.RoomB]);
            linkPos[l] = caDoors.Count;
            caDoors.Add(l);
        }
        foreach (var d in mb.AllDoors)                                // the two-room doors also go to the CA
        {
            (d.A, d.B) = (-1, -1);
            if (d.RoomA < 0 || d.RoomB < 0) continue;                 // a wall
            (d.A, d.B) = (index[d.RoomA], index[d.RoomB]);
            caDoors.Add(d);
        }
        foreach (var r in rooms)
        {
            (r.LeftRoom, r.LeftPerm, r.RightRoom, r.RightPerm) = (-1, 0, -1, 0);
            if (r.LDoor is { } ld) (r.LeftRoom, r.LeftPerm) = (ld.RoomA >= 0 && index.TryGetValue(ld.RoomA, out var li) ? li : -1, ld.Perm);
            if (r.RDoor is { } rd) (r.RightRoom, r.RightPerm) = (rd.RoomB >= 0 && index.TryGetValue(rd.RoomB, out var rj) ? rj : -1, rd.Perm);
            r.Links = mb.Links.Where(l => (l.RoomA == r.MapId || l.RoomB == r.MapId) && linkPos.ContainsKey(l)).Select(l => linkPos[l]).ToArray();
            int[] Map(IEnumerable<int> ids) => ids.Where(index.ContainsKey).Select(i => index[i]).ToArray();
            r.Neighbours = Map(r.Nb);
            r.SideNeighbours = r.Side.Select(s => Map(s)).ToArray();
        }
        w.Metarooms.Clear();
        foreach (int id in mb.MetaOrder)                               // the map's metaroom list order (Map +0x41C8)
        {
            if (!mb.MetaInfos.TryGetValue(id, out var mi)) continue;
            w.Metarooms.Add((id, mi.X, mi.Y, mi.Right, mi.Bottom));
            if (BackgroundSets.ContainsKey(id)) continue;               // a new metaroom: its first background is the current one
            BackgroundSets[id] = new SortedSet<string>(StringComparer.Ordinal) { mi.Background };
            if (mi.Background.Length > 0) w.MetaroomBackground[id] = mi.Background; else w.MetaroomBackground.Remove(id);
        }
        (w.MinX, w.MinY, w.Width, w.FloorY) = (0, 0, mb.Width, mb.Height);
        w.RebuildMap();
    }
}
