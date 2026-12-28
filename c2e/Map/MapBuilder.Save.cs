namespace Anima.C2E.Map;

/// <summary>The builder's whole state in the terrarium's save, so map commands keep working after a load.</summary>
public sealed partial class MapBuilder
{
    public void Write(BinaryWriter o)
    {
        o.Write(Cell); o.Write(Width); o.Write(Height); o.Write(MaxRight); o.Write(MaxBottom);
        o.Write(MetaBase); o.Write(RoomBase); o.Write(HighWater); o.Write(MetaHigh);

        void Ints(ICollection<int> list) { o.Write(list.Count); foreach (int x in list) o.Write(x); }
        Ints(MetaOrder); Ints(RoomOrder);

        // doors are shared: each once (AllDoors first, in its order), the rooms' lists by index
        var doors = new List<Door>();
        var index = new Dictionary<Door, int>(ReferenceEqualityComparer.Instance);
        int Of(Door? d)
        {
            if (d == null) return -1;
            if (!index.TryGetValue(d, out int i)) { index[d] = i = doors.Count; doors.Add(d); }
            return i;
        }
        foreach (var d in AllDoors) Of(d);
        var rooms = Rooms.Values.OrderBy(r => r.MapId).ToList();
        foreach (var r in rooms)
        {
            foreach (var list in new[] { r.Doors, r.Floor, r.Ceiling, r.Left, r.Right }) foreach (var d in list) Of(d);
            Of(r.LDoor); Of(r.RDoor);
        }
        o.Write(doors.Count);
        foreach (var d in doors)
        {
            o.Write(d.Horizontal); o.Write(d.Perm); o.Write(d.Count); o.Write(d.RoomA); o.Write(d.RoomB);
            o.Write(d.Sx); o.Write(d.Sy); o.Write(d.Ex); o.Write(d.Ey); o.Write(d.Dx); o.Write(d.Dy); o.Write(d.Length);
            o.Write(d.BoxX0); o.Write(d.BoxY0); o.Write(d.BoxX1); o.Write(d.BoxY1); o.Write(d.WA); o.Write(d.WB);
        }
        o.Write(AllDoors.Count);

        o.Write(rooms.Count);
        foreach (var r in rooms)
        {
            o.Write(r.MapId); o.Write(r.Metaroom); o.Write(r.Type);
            o.Write(r.Xl); o.Write(r.Xr); o.Write(r.Ytl); o.Write(r.Ytr); o.Write(r.Ybl); o.Write(r.Ybr);
            o.Write(r.Cx); o.Write(r.Cy); o.Write(r.BoxX0); o.Write(r.BoxY0); o.Write(r.BoxX1); o.Write(r.BoxY1);
            o.Write(r.Perimeter); o.Write(r.WSum); o.Write(r.MinPerm); o.Write(r.LeftN); o.Write(r.RightN);
            foreach (var list in new[] { r.Doors, r.Floor, r.Ceiling, r.Left, r.Right }) Ints(list.Select(Of).ToList());
            o.Write(Of(r.LDoor)); o.Write(Of(r.RDoor));
            Ints(r.Nb);
            foreach (var s in r.Side) Ints(s);
        }

        o.Write(_meta.Count);
        foreach (var (id, members) in _meta.OrderBy(m => m.Key)) { o.Write(id); Ints(members); }
        o.Write(MetaInfos.Count);
        foreach (var (id, m) in MetaInfos) { o.Write(id); o.Write(m.X); o.Write(m.Y); o.Write(m.W); o.Write(m.H); o.Write(m.Background); }

        o.Write(Gw); o.Write(Gh);
        foreach (var cell in Grid) Ints(cell);
        o.Write(Links.Count);
        foreach (var l in Links) { o.Write(l.RoomA); o.Write(l.RoomB); o.Write(l.Perm); o.Write(l.Length); o.Write(l.WA); o.Write(l.WB); }

        // what a C2E save keeps (world file 80)
        o.Write(Kept != null);
        if (Kept is { } k)
        {
            o.Write(k.X4); o.Write(k.X3e9c); o.Write(k.LastRoom); o.Write(k.LastMetaroom); o.Write(k.V4214[0]); o.Write(k.V4214[1]);
            Ints(k.FreeIds);
            o.Write(k.Walls.Length); foreach (var wl in k.Walls) { o.Write(wl[0]); o.Write(wl[1]); }
            o.Write(k.Rooms.Count); foreach (var (id, x) in k.Rooms) { o.Write(id); o.Write(x.Music); o.Write(x.Xcc); o.Write(x.CaNew); }
            o.Write(k.Metarooms.Count);
            foreach (var (id, x) in k.Metarooms)
            {
                o.Write(id); o.Write(x.X20); o.Write(x.X24); o.Write(x.Music);
                o.Write(x.Backgrounds.Length); foreach (var b in x.Backgrounds) o.Write(b);
                Ints(x.Rooms);
            }
        }
    }

    public static MapBuilder Read(BinaryReader i)
    {
        float cell = i.ReadSingle(), width = i.ReadSingle(), height = i.ReadSingle();
        var mb = new MapBuilder(width, height, cell)
        {
            MaxRight = i.ReadSingle(), MaxBottom = i.ReadSingle(),
            MetaBase = i.ReadInt32(), RoomBase = i.ReadInt32(), HighWater = i.ReadInt32(), MetaHigh = i.ReadInt32(),
        };
        List<int> Ints() => Enumerable.Range(0, i.ReadInt32()).Select(_ => i.ReadInt32()).ToList();

        mb.MetaOrder.AddRange(Ints()); mb.RoomOrder.AddRange(Ints());

        var doors = new Door[i.ReadInt32()];
        for (int k = 0; k < doors.Length; k++)
        {
            var d = new Door(i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), 0, 0, 0, 0);
            d.Sx = i.ReadSingle(); d.Sy = i.ReadSingle(); d.Ex = i.ReadSingle(); d.Ey = i.ReadSingle();
            d.Dx = i.ReadSingle(); d.Dy = i.ReadSingle(); d.Length = i.ReadSingle();
            d.BoxX0 = i.ReadSingle(); d.BoxY0 = i.ReadSingle(); d.BoxX1 = i.ReadSingle(); d.BoxY1 = i.ReadSingle();
            d.WA = i.ReadSingle(); d.WB = i.ReadSingle();
            doors[k] = d;
        }
        mb.AllDoors.AddRange(doors.Take(i.ReadInt32()));

        int rooms = i.ReadInt32();
        for (int k = 0; k < rooms; k++)
        {
            var r = new Room
            {
                MapId = i.ReadInt32(), Metaroom = i.ReadInt32(), Type = i.ReadInt32(),
                Xl = i.ReadSingle(), Xr = i.ReadSingle(), Ytl = i.ReadSingle(), Ytr = i.ReadSingle(), Ybl = i.ReadSingle(), Ybr = i.ReadSingle(),
                Cx = i.ReadSingle(), Cy = i.ReadSingle(), BoxX0 = i.ReadSingle(), BoxY0 = i.ReadSingle(), BoxX1 = i.ReadSingle(), BoxY1 = i.ReadSingle(),
                Perimeter = i.ReadSingle(), WSum = i.ReadSingle(), MinPerm = i.ReadInt32(), LeftN = i.ReadInt32(), RightN = i.ReadInt32(),
            };
            foreach (var list in new[] { r.Doors, r.Floor, r.Ceiling, r.Left, r.Right }) list.AddRange(Ints().Select(n => doors[n]));
            int ld = i.ReadInt32(), rd = i.ReadInt32();
            (r.LDoor, r.RDoor) = (ld < 0 ? null : doors[ld], rd < 0 ? null : doors[rd]);
            r.Nb.AddRange(Ints());
            foreach (var s in r.Side) s.AddRange(Ints());
            mb.Rooms.Add(r.MapId, r);
        }

        int metas = i.ReadInt32();
        for (int k = 0; k < metas; k++) { int id = i.ReadInt32(); mb._meta[id] = Ints(); }
        int infos = i.ReadInt32();
        for (int k = 0; k < infos; k++)
            mb.MetaInfos.Add(i.ReadInt32(), new MetaInfo(i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadSingle(), i.ReadString()));

        (mb.Gw, mb.Gh) = (i.ReadInt32(), i.ReadInt32());
        mb.Grid = new List<int>[mb.Gw * mb.Gh];
        for (int k = 0; k < mb.Grid.Length; k++) mb.Grid[k] = Ints();
        int links = i.ReadInt32();
        for (int k = 0; k < links; k++)
            mb.Links.Add(new Link { RoomA = i.ReadInt32(), RoomB = i.ReadInt32(), Perm = i.ReadInt32(), Length = i.ReadSingle(), WA = i.ReadSingle(), WB = i.ReadSingle() });
        if (i.ReadBoolean())
        {
            var k = new MapSaveKept { X4 = i.ReadInt32(), X3e9c = i.ReadInt32(), LastRoom = i.ReadInt32(), LastMetaroom = i.ReadInt32(),
                                      V4214 = [i.ReadSingle(), i.ReadSingle()] };
            k.FreeIds = Ints().ToArray();
            k.Walls = Enumerable.Range(0, i.ReadInt32()).Select(_ => new[] { i.ReadSingle(), i.ReadSingle() }).ToArray();
            int n = i.ReadInt32();
            for (int x = 0; x < n; x++) { int id = i.ReadInt32(); k.Rooms[id] = new MapSaveRoom(i.ReadString(), i.ReadInt32()) { CaNew = i.ReadSingle() }; }
            n = i.ReadInt32();
            for (int x = 0; x < n; x++)
            {
                int id = i.ReadInt32(); int x20 = i.ReadInt32(), x24 = i.ReadInt32(); string music = i.ReadString();
                var bgs = Enumerable.Range(0, i.ReadInt32()).Select(_ => i.ReadString()).ToArray();
                k.Metarooms[id] = new MapSaveMeta(x20, x24, music, bgs, Ints().ToArray());
            }
            mb.Kept = k;
        }
        return mb;
    }
}
