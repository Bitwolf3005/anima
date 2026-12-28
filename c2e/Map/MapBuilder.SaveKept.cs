namespace Anima.C2E.Map;

/// <summary>What <see cref="WorldSave.Map"/> writes beyond the builder's own rooms, doors and metarooms: a loaded save's
/// <see cref="Kept"/> as it is, or for a MAPK-built map the same fields made from the builder.</summary>
public sealed partial class MapBuilder
{
    /// <summary>The metarooms in the order the map keeps them (Map +0x41C8), with their info.</summary>
    public IEnumerable<(int Id, MetaInfo Info)> OrderedMetas => MetaOrder.Where(MetaInfos.ContainsKey).Select(id => (id, MetaInfos[id]));

    public MapSaveKept SaveKept(C2EWorld w)
    {
        if (Kept != null) return Kept;
        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);
        var metas = OrderedMetas.ToList();
        return new MapSaveKept
        {
            // Map +4 / +0x3E9C: how many rooms / metarooms; +8 / +0x3EA0 the highest ids; +0x3E90 the room ids as added
            X4 = Rooms.Count, X3e9c = metas.Count, LastRoom = HighWater, LastMetaroom = MetaHigh,
            V4214 = [MaxRight, MaxBottom], FreeIds = RoomOrder.ToArray(),
            Walls = AllDoors.Select(d => new[] { d.WA, d.WB }).ToArray(),
            // room: music (SaveBuild takes the world's), +0xCC the lowest door permeability
            Rooms = Rooms.Values.ToDictionary(r => r.MapId, r => new MapSaveRoom("", r.MinPerm)),
            // metaroom: +0x20 / +0x24 the width and height (floats), music, backgrounds, rooms
            Metarooms = metas.ToDictionary(m => m.Id, m => new MapSaveMeta(Bits(m.Info.W), Bits(m.Info.H), "",
                (w.MapEditor.BackgroundSets.GetValueOrDefault(m.Id) ?? new() { m.Info.Background }).ToArray(),
                _meta[m.Id].ToArray())),
        };
    }
}
