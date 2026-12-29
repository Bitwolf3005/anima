using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace Anima.C2E.Game;

/// <summary>
/// DS's own world save (a zlib-compressed CreaturesArchive), read and written by one description per class:
/// every codec reads when <c>_w</c> is null and writes the value it is given otherwise, so a save written back from what
/// was read must match byte for byte. Field names follow a separate reader of the format, which documents each class;
/// <see cref="ToJson"/> gives the same tree as that reader, for checking.
/// </summary>
public sealed class SaveFile
{
    /// <summary>A record's fields in the order read.</summary>
    public sealed class Rec : Dictionary<string, object?> { }
    /// <summary>PersistentObject*: <see cref="Target"/> is the object (with _id, _class, _at), or for the archive's two
    /// special pointers Special = -3 (4 raw bytes follow) or -4 (root). A null pointer is a null value.</summary>
    public sealed record Ref(Rec? Target, bool IsNew, int Special = 0, int Raw = 0);
    /// <summary>CAOSVar: int, float, string or Ref/null, and the flag word at +4.</summary>
    public sealed record Var(object? Value, int Flag)
    {
        /// <summary>What CAOS reads: a set flag (BecomeAZeroedIntegerOnYourNextRead @0041A680) means integer 0.</summary>
        public object? Read => Flag != 0 ? 0 : Value;
    }
    /// <summary>A fixed-size character field, all its bytes kept.</summary>
    public sealed record FixedText(string Chars);
    /// <summary>float*: element <see cref="Index"/> of <c>Owner[Key]</c> (the field itself when Index is -1), or null. The
    /// archive numbers the floats that can be pointed at in the order written (WriteFloatRefTarget @00546480), so
    /// <see cref="Id"/>, the number read, only holds for the file it came from; writing counts again.</summary>
    public sealed record FloatPtr(Rec? Owner, string Key, int Index, int Id);

    delegate object? C(object? v);

    public string Header { get; private set; } = "";
    public Rec World { get; private set; } = new();
    public List<Rec> Objects { get; } = new();

    byte[] _d = [];
    int _p;
    MemoryStream? _w;
    readonly List<string> _classes = new();
    readonly Dictionary<Rec, int> _written = new(ReferenceEqualityComparer.Instance);
    readonly List<(Rec Owner, string Key, int Index)> _targets = new();                          // reading
    readonly Dictionary<(Rec Owner, string Key, int Index), int> _targetIds = new();             // writing; Rec by reference

    public static SaveFile Load(string path)
    {
        var (header, data) = Unpack(File.ReadAllBytes(path));
        return Parse(header, data, path);
    }

    /// <summary>A save to write: the header text and the world record.</summary>
    public static SaveFile Of(string header, Rec world) => new() { Header = header, World = world };

    /// <summary>Reads a decompressed archive; <paramref name="path"/> is for the error text.</summary>
    public static SaveFile Parse(string header, byte[] data, string path)
    {
        var s = new SaveFile { Header = header, _d = data };
        s.World = (Rec)s.Record(s.WorldBody)(null)!;
        if (s._p != data.Length) throw new InvalidDataException($"{path}: {data.Length - s._p} bytes left after the world");
        return s;
    }

    /// <summary>The archive version and root object of a CREA chunk (PRAY ExportHelper @0056B8F0): version int, then one
    /// object (the creature, agent-archive style) and everything it owns. The chunk is a whole CreaturesArchive file.</summary>
    public Ref? Root { get; private set; }
    public int Version { get; private set; }

    public static SaveFile ParseObjectArchive(byte[] file, string path = "")
    {
        var (header, data) = Unpack(file);
        var s = new SaveFile { Header = header, _d = data };
        s.Version = s.RInt();
        s.Root = (Ref?)s.Obj(null);
        if (s._p != data.Length) throw new InvalidDataException($"{path}: {data.Length - s._p} bytes left after the root object");
        return s;
    }

    /// <summary>The archive (uncompressed) of a root-object save: the version, then the object graph.</summary>
    public byte[] SerializeObjectArchive()
    {
        _w = new MemoryStream();
        _classes.Clear();
        _written.Clear();
        _targetIds.Clear();
        try
        {
            WInt(Version);
            Obj(Root);
            return _w.ToArray();
        }
        finally { _w = null; }
    }

    /// <summary>GLST chunk: version int, then moniker → CreatureHistory (the world save's "histories" map).</summary>
    public Rec? Histories { get; private set; }

    public static SaveFile ParseHistoryArchive(byte[] file, string path = "")
    {
        var (header, data) = Unpack(file);
        var s = new SaveFile { Header = header, _d = data };
        s.Version = s.RInt();
        s.Histories = (Rec?)s.Map(s.Record(s.History))(null);
        if (s._p != data.Length) throw new InvalidDataException($"{path}: {data.Length - s._p} bytes left after the histories");
        return s;
    }

    /// <summary>The header text every archive file starts with (CreaturesArchive).</summary>
    public const string ArchiveHeader = "Creatures Evolution Engine - Archived information file. zLib 1.13 compressed.";

    /// <summary>A CREA chunk to write: the archive version and the creature's record (agent-archive style).</summary>
    public static SaveFile OfObject(int version, Ref root) => new() { Header = ArchiveHeader, Version = version, Root = root };

    /// <summary>A GLST chunk to write: the version and the moniker → CreatureHistory map.</summary>
    public static SaveFile OfHistories(int version, Rec histories) => new() { Header = ArchiveHeader, Version = version, Histories = histories };

    public byte[] SerializeHistoryArchive()
    {
        _w = new MemoryStream();
        try
        {
            WInt(Version);
            Map(Record(History))(Histories);
            return _w.ToArray();
        }
        finally { _w = null; }
    }

    /// <summary>The header text and the decompressed archive.</summary>
    public static (string, byte[]) Unpack(byte[] file)
    {
        int i = Array.IndexOf(file, (byte)0x1a);
        if (i < 0 || file[i + 1] != 4) throw new InvalidDataException("not a CreaturesArchive");
        var data = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(file, i + 2, file.Length - i - 2), CompressionMode.Decompress))
            z.CopyTo(data);
        return (Encoding.Latin1.GetString(file, 0, i), data.ToArray());
    }

    /// <summary>
    /// The whole save file. DS's own deflate is zlib 1.1.3 and ours is not, so the compressed bytes differ for most
    /// saves; the engine only inflates them.
    /// </summary>
    public static byte[] Pack(string header, byte[] archive)
    {
        var file = new MemoryStream();
        file.Write(Encoding.Latin1.GetBytes(header));
        file.WriteByte(0x1a);
        file.WriteByte(4);
        using (var z = new ZLibStream(file, CompressionLevel.Optimal, leaveOpen: true)) z.Write(archive);
        return file.ToArray();
    }

    /// <summary>Writes the save file, through a temporary file so a failed write leaves the old one.</summary>
    public void Save(string path) => Write(path, Header, Serialize());

    /// <summary><see cref="Save"/> for an archive already serialized.</summary>
    public static void Write(string path, string header, byte[] archive)
    {
        File.WriteAllBytes(path + ".tmp", Pack(header, archive));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>The archive (uncompressed) written back from <see cref="World"/>.</summary>
    public byte[] Serialize()
    {
        _w = new MemoryStream();
        _classes.Clear();
        _written.Clear();
        _targetIds.Clear();
        try
        {
            Record(WorldBody)(World);
            return _w.ToArray();
        }
        finally { _w = null; }
    }

    /// <summary>How many objects of each class <see cref="Serialize"/> writes (a record shared or copied shows here).</summary>
    public SortedDictionary<string, int> Census()
    {
        Serialize();
        var n = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in _written.Keys) n[(string)r["_class"]!] = n.GetValueOrDefault((string)r["_class"]!) + 1;
        return n;
    }

    // ----------------------------------------------------------- primitives

    ReadOnlySpan<byte> Take(int n)
    {
        if (n < 0 || n > _d.Length - _p) throw new InvalidDataException($"{n} bytes run past the end at 0x{_p:x}");
        var s = _d.AsSpan(_p, n);
        _p += n;
        return s;
    }

    int RInt() => BitConverter.ToInt32(Take(4));
    void WInt(int v) => _w!.Write(BitConverter.GetBytes(v));

    object? Int(object? v)
    {
        if (_w == null) return RInt();
        WInt((int)v!);
        return v;
    }

    object? Float(object? v)
    {
        if (_w == null) return BitConverter.ToSingle(Take(4));
        _w.Write(BitConverter.GetBytes((float)v!));
        return v;
    }

    object? Byte(object? v)
    {
        if (_w == null) return (int)Take(1)[0];
        _w.WriteByte((byte)(int)v!);
        return v;
    }

    object? Short(object? v)    // signed
    {
        if (_w == null) return (int)BitConverter.ToInt16(Take(2));
        _w.Write(BitConverter.GetBytes((short)(int)v!));
        return v;
    }

    object? UShort(object? v)
    {
        if (_w == null) return (int)BitConverter.ToUInt16(Take(2));
        _w.Write(BitConverter.GetBytes((ushort)(int)v!));
        return v;
    }

    C Bytes(int n) => v =>
    {
        if (_w == null) return Take(n).ToArray();
        var b = (byte[])v!;
        if (b.Length != n) throw new InvalidDataException($"raw block of {b.Length} bytes, expected {n}");
        _w.Write(b);
        return v;
    };

    object? Str(object? v)
    {
        if (_w == null) return Encoding.Latin1.GetString(Take(RInt()));
        var b = Encoding.Latin1.GetBytes((string)v!);
        WInt(b.Length);
        _w.Write(b);
        return v;
    }

    C Fixed(int chars) => v =>
        new FixedText(Encoding.Latin1.GetString((byte[])Bytes(chars)(v is FixedText t ? Encoding.Latin1.GetBytes(t.Chars) : null)!));

    // ----------------------------------------------------------- combinators

    /// <summary>A count the writer takes from the data.</summary>
    int Count(int have) => (int)Int(have)!;

    static int Len(object? v) => v is System.Collections.ICollection c ? c.Count : 0;

    C Times(int n, C item) => v =>
    {
        var have = (List<object?>?)v;
        if (_w != null && have!.Count != n) throw new InvalidDataException($"{have.Count} items, expected {n}");
        if (_w == null && (n < 0 || n > _d.Length - _p)) throw new InvalidDataException($"bad count {n} at 0x{_p:x}");
        var list = new List<object?>(n);
        for (int i = 0; i < n; i++) list.Add(item(have?[i]));
        return list;
    };

    C ListOf(C item) => v => Times(Count(Len(v)), item)(v);

    /// <summary>Values of different kinds in a row.</summary>
    C Tup(params C[] items) => v =>
    {
        var have = (List<object?>?)v;
        var list = new List<object?>(items.Length);
        for (int i = 0; i < items.Length; i++) list.Add(items[i](have?[i]));
        return list;
    };

    C Record(Action<Rec> body) => v =>
    {
        var r = (Rec?)v ?? new Rec();
        body(r);
        return r;
    };

    /// <summary>A count, then (key string, value) pairs.</summary>
    C Map(C value) => v =>
    {
        var have = (Rec?)v;
        int n = Count(Len(v));
        var map = new Rec();
        if (_w == null)
            for (int i = 0; i < n; i++)
            {
                var k = (string)Str(null)!;
                map.Add(k, value(null));
            }
        else
            foreach (var (k, x) in have!) { Str(k); value(x); }
        return _w == null ? map : have;
    };

    static readonly bool Trace = Environment.GetEnvironmentVariable("DSTRACE") != null;
    void F(Rec r, string key, C codec)
    {
        if (Trace && _w == null) Console.Error.WriteLine($"  0x{_p:x} {r.GetValueOrDefault("_class")}.{key}");
        r[key] = codec(_w == null ? null : r[key]);
    }
    void All(Rec r, string keys, C codec) { foreach (var k in keys.Split(' ')) F(r, k, codec); }
    void Ints(Rec r, string keys) => All(r, keys, Int);
    void Floats(Rec r, string keys) => All(r, keys, Float);

    C IntsN(int n) => Times(n, Int);
    C FloatsN(int n) => Times(n, Float);
    C Vec2 => FloatsN(2);
    C Point => IntsN(2);
    C Ints3 => IntsN(3);
    C IntList => ListOf(Int);
    C Objs => ListOf(Obj);
    C Strings => ListOf(Str);

    // ----------------------------------------------------------- float targets and refs

    /// <summary>The floats of <c>r[key]</c> (n of them, or the one float when n is 0), each of which can be pointed at.</summary>
    void Target(Rec r, string key, int n = 0)
    {
        F(r, key, n == 0 ? Float : FloatsN(n));
        for (int i = n == 0 ? -1 : 0; i < n; i++)
            if (_w == null) _targets.Add((r, key, i));
            else _targetIds.Add((r, key, i), _targetIds.Count);
    }

    void Targets(Rec r, string keys) { foreach (var k in keys.Split(' ')) Target(r, k); }

    object? FloatRef(object? v)
    {
        if (_w == null)
        {
            int id = RInt();
            if (id == -1) return new FloatPtr(null, "", -1, id);
            if (id < 0 || id >= _targets.Count) throw new InvalidDataException($"float ref {id} at 0x{_p - 4:x}, {_targets.Count} targets so far");
            var (owner, key, index) = _targets[id];
            return new FloatPtr(owner, key, index, id);
        }
        var p = (FloatPtr)v!;
        if (p.Owner == null) WInt(-1);
        else if (_targetIds.TryGetValue((p.Owner, p.Key, p.Index), out int at)) WInt(at);
        else throw new InvalidDataException($"float ref to {p.Key}[{p.Index}], which isn't written before it");
        return v;
    }

    // ----------------------------------------------------------- objects and CAOSVars

    object? Obj(object? v)
    {
        if (_w != null) { WriteObj((Ref?)v); return v; }
        int at = _p, id = RInt();
        if (id == -2) return null;
        if (id == -3) return new Ref(null, false, -3, RInt());
        if (id == -4) return new Ref(null, false, -4);
        if (id >= 0 && id < Objects.Count) return new Ref(Objects[id], false);
        if (id != Objects.Count) throw new InvalidDataException($"object id {id} at 0x{at:x}, expected {Objects.Count}");
        int cls = RInt();
        if (cls == _classes.Count) _classes.Add((string)Str(null)!);
        else if (cls < 0 || cls > _classes.Count) throw new InvalidDataException($"bad class index {cls} at 0x{at:x}");
        var rec = new Rec { ["_id"] = id, ["_class"] = _classes[cls], ["_at"] = at };
        Objects.Add(rec);
        Marker("OBST");
        try { Payload(Alias(_classes[cls]), rec); }
        catch (InvalidDataException e) when (!e.Message.Contains(" in ")) { throw new InvalidDataException($"{e.Message} in {_classes[cls]} #{id} (at 0x{at:x})"); }
        Marker("OBEN");
        return new Ref(rec, true);
    }

    /// <summary>The version gates compare against this: the archive's version, or "newest" for a world save (which
    /// carries its own <c>archive_version</c> and is only ever the current one).</summary>
    int V => Version != 0 ? Version : int.MaxValue;

    /// <summary>CreaturesArchive::Read @005460E0: before version 14 the class name "Creature" means SkeletalCreature.</summary>
    string Alias(string cls) => cls == "Creature" && V < 14 ? "SkeletalCreature" : cls;

    void WriteObj(Ref? r)
    {
        if (r == null) { WInt(-2); return; }
        if (r.Special != 0)
        {
            WInt(r.Special);
            if (r.Special == -3) WInt(r.Raw);
            return;
        }
        var rec = r.Target!;
        if (_written.TryGetValue(rec, out int id)) { WInt(id); return; }
        WInt(_written.Count);
        _written.Add(rec, _written.Count);
        var name = (string)rec["_class"]!;
        int cls = _classes.IndexOf(name);
        if (cls < 0)
        {
            WInt(_classes.Count);
            _classes.Add(name);
            Str(name);
        }
        else WInt(cls);
        Marker("OBST");
        Payload(name, rec);
        Marker("OBEN");
    }

    void Marker(string want)
    {
        int at = _p;
        if ((string)Str(want)! != want) throw new InvalidDataException($"expected {want} at 0x{at:x}");
    }

    object? CaosVar(object? v)
    {
        var have = (Var?)v;
        int type = _w == null ? RInt() : have!.Value switch { int => 0, float => 1, string => 2, _ => 3 };
        if (_w != null) WInt(type);
        object? value = type switch
        {
            0 => Int(have?.Value),
            1 => Float(have?.Value),
            2 => Str(have?.Value),
            3 => Obj(have?.Value),
            _ => throw new InvalidDataException($"bad CAOSVar type {type} at 0x{_p - 4:x}"),
        };
        return new Var(value, (int)Int(have?.Flag)!);
    }

    // ----------------------------------------------------------- the world

    void WorldBody(Rec w)
    {
        Ints(w, "archive_version");
        F(w, "name", Str);
        Ints(w, "zero");
        F(w, "tints", ListOf(Record(t => { Ints(t, "version"); F(t, "rgb_rot_swap", Times(5, Byte)); })));
        F(w, "scriptorium", Record(s => { Ints(s, "version"); F(s, "scripts", Objs); }));
        F(w, "map", Record(MapBody));
        Ints(w, "seasons days_per_season day_minutes days_per_year world_tick paused");
        F(w, "selected_creature", Obj);
        F(w, "game_vars", Map(CaosVar));
        F(w, "installed_folders", Strings);
        F(w, "messages", Record(m => All(m, "delayed immediate",ListOf(Record(Message)))));
        Ints(w, "x7b5c");
        F(w, "file_lists", Times(3, ListOf(Record(FilePath))));
        F(w, "strings", Strings);
        F(w, "world_uid", Str);
        F(w, "histories", Map(Record(History)));
        F(w, "agent_manager", Record(am =>
        {
            F(am, "agents", ListOf(v =>
            {
                var have = (List<object?>?)v;
                int unid = (int)Int(_w == null ? null : have == null ? -1 : have[0])!;
                return unid == -1 ? null : new List<object?> { unid, Obj(have?[1]) };
            }));
            F(am, "smell_categories", IntsN(20));
            F(am, "handles", Objs);
            Ints(am, "base_unique_id");
            F(am, "deferred_scripts", ListOf(Record(d => { Ints(d, "x"); F(d, "vars", Times(3, CaosVar)); })));
        }));
        F(w, "main_camera", Record(c => { Camera(c); F(c, "remote_cameras", Objs); }));
        F(w, "modules", Modules);
    }

    object? Modules(object? v)
    {
        var have = (Rec?)v;
        var modules = new Rec();
        if (_w != null)
        {
            foreach (var (name, m) in have!) { Str(name); Module(name, (Rec)m!); }
            Str("");
            return have;
        }
        while ((string)Str(null)! is { Length: > 0 } name)
        {
            var m = new Rec();
            Module(name, m);
            modules.Add(name, m);
        }
        return modules;
    }

    void Module(string name, Rec m)
    {
        if (name != "netbabel") throw new InvalidDataException($"no reader for module {name} at 0x{_p:x}");
        All(m, "whose_wanted hearing", Map(Objs));
        All(m, "nickname user_id", Str);
    }

    void FilePath(Rec r) { Ints(r, "x0"); F(r, "name", Str); Ints(r, "dir"); }
    C Path => Record(FilePath);

    void Message(Rec m)
    {
        F(m, "from_", CaosVar);
        F(m, "to", Obj);
        Ints(m, "message");
        All(m, "p1 p2", CaosVar);
        Ints(m, "time");
    }

    void History(Rec h)
    {
        All(h, "moniker name", Str);
        Ints(h, "gender genus variant");
        F(h, "events", ListOf(Record(e =>
        {
            Ints(e, "type world_tick age_ticks real_time stage");
            All(e, V < 0x10 ? "mon1 mon2 user_text photo world_name world_uid" : "mon1 mon2 user_text photo world_name world_uid network_user", Str);
            if (V >= 0x17) Ints(e, "x84");
            if (V > 0x1b) F(e, "s88", Str);
        })));
        Ints(h, "mutations crossovers");
        if (V >= 0x17) Ints(h, "x44 warp_veteran");
        if (V > 0x1b) F(h, "s34", Str);
    }

    // ----------------------------------------------------------- map

    void MapBody(Rec m)
    {
        Ints(m, "x4 x3e9c last_room last_metaroom x3ea4 x4208 x420c x4210");
        F(m, "v4214", Vec2);
        Ints(m, "grid_w grid_h x5b24");
        F(m, "rooms", Times((int)m["last_room"]! + 1, Obj));
        F(m, "free_room_ids?", IntList);
        F(m, "metarooms", Times((int)m["last_metaroom"]! + 1, Obj));
        F(m, "int_41c8", IntList);
        F(m, "doors", Objs);
        F(m, "grid", ListOf(IntList));
        if (Len(m["grid"]) != (int)m["grid_w"]! * (int)m["grid_h"]!) throw new InvalidDataException("grid cell count");
        F(m, "ca_rates", Times(16, Times(20, FloatsN(4))));
        All(m, "list_41d8 list_4200", Objs);
    }

    void MetaRoom(Rec m)
    {
        Ints(m, "id");
        All(m, "top_left bottom_right", Vec2);
        Ints(m, "x20 x24");
        F(m, "rooms", IntList);
        F(m, "backgrounds", Strings);
        All(m, "background music", Str);
    }

    void Room(Rec m)
    {
        Ints(m, "id metaroom");
        All(m, "floor_left floor_right floor_vec ceiling_left ceiling_right ceiling_vec centre bbox_top_left bbox_bottom_right", Vec2);
        Ints(m, "xcc");
        F(m, "doors", Record(d => All(d, "all floor ceiling left right", Objs)));
        F(m, "neighbours", Record(d => All(d, "left right up down all", IntList)));
        Ints(m, "type");
        F(m, "ca", Times(20, FloatsN(3)));
        F(m, "x1c4", FloatsN(4));
        F(m, "music", Str);
        F(m, "x1e4", Point);
        All(m, "obj_1ec obj_1f0", Obj);
        F(m, "links", Objs);
    }

    void Door(Rec d)
    {
        Ints(d, "horizontal permeability n_rooms");
        F(d, "rooms", Point);
        All(d, "start end vec", Vec2);
        Floats(d, "length");
        F(d, "line", Times(2, Vec2));
        Floats(d, "x44 x48");
    }

    void Link(Rec l)
    {
        F(l, "rooms", Point);
        Ints(l, "strength");
        Floats(l, "distance x10 x14");
    }

    // ----------------------------------------------------------- agents

    void Agent(Rec a)
    {
        Ints(a, "version unid?_b70 a90");
        F(a, "classifier", IntsN(4));
        Ints(a, "attr bhvr b6c b7c paused imsk b5c tick clac?_c18");
        All(a, "b44_obj handle_b78 handle_b74", Obj);
        Floats(a, "rnge");
        Ints(a, "c4c");
        F(a, "x18", IntsN(4));
        All(a, "vec_b24 vec_b34", ListOf(Vec2));
        All(a, "position float_pos vec_bb8", Vec2);
        Ints(a, "elas fric bf8 bfc c00 aero perm");
        Floats(a, "accg");
        Ints(a, "c10 c14");
        F(a, "handle_bdc", Obj);
        F(a, "handles_be0", Objs);
        F(a, "c2c_c3c", IntsN(7));
        Ints(a, "c48 c54 clac?_c1c");
        F(a, "c20", Ints3);
        if (V < 0xf) F(a, "machine", Record(Vm));    // one CAOSMachine, inline, instead of the two queues
        else All(a, "rooms_ac8 rooms_af8", Objs);
        All(a, "ports_in ports_out", Objs);
        F(a, "ov", ListOf(CaosVar));
        if (Len(a["ov"]) != 100) throw new InvalidDataException("expected 100 object variables");
        if (V > 0x14) F(a, "name_vars", ListOf(Times(2, CaosVar)));
        F(a, "genomes", Strings);
        Ints(a, "c88");
        F(a, "voice", IntsN(3 * 27 + 32 * 2));
        Ints(a, "b7d");
        Floats(a, "width height");
        if (V >= 0x25)
        {
            F(a, "c80_c5c", IntsN(7));
            F(a, "presence", Presence);
            F(a, "c83_c6c", IntsN(4));
            F(a, "vec_bc4", Vec2);
            F(a, "box_c70", FloatsN(4));
            Ints(a, "bc0");
        }
        else    // older archives: each field from the version that added it (Agent::Read @004923F0)
        {
            F(a, "c80_c5c", IntsN(V > 0x19 ? 7 : 6));    // c82 from version 0x1a
            if (V > 0x15) F(a, "presence", Presence);
            if (V > 0x18) Ints(a, "c83");
            if (V >= 0x1b) Ints(a, "cb0");
            if (V >= 0x24)
            {
                Ints(a, "c68 c6c");
                F(a, "vec_bc4", Vec2);
                F(a, "box_c70", FloatsN(4));
            }
        }
        Ints(a, "trailer");
    }

    C Presence => Record(p =>
    {
        F(p, "angle1", Tup(Int, Vec2));
        F(p, "v", Vec2);
        F(p, "angle2", Tup(Int, Vec2));
        F(p, "circle", Tup(Vec2, Int));
        F(p, "angle3", Tup(Int, Vec2));
        F(p, "ints", Ints3);
        F(p, "v2", Vec2);
    });

    /// <summary>A presence block from its archive bytes (<see cref="Anima.C2E.Physics.Presence.Write"/>).</summary>
    public static Rec ParsePresence(byte[] bytes) => (Rec)new SaveFile { _d = bytes }.Presence(null)!;

    /// <summary>A SkeletalCreature record's body part records: the body, the limb chains (the head first) and the
    /// head's ears and hair.</summary>
    public static IEnumerable<Rec> BodyParts(Rec skeletal)
    {
        static IEnumerable<Rec> Chain(object? r)
        {
            for (var p = (r as Ref)?.Target; p != null; p = p.TryGetValue("next", out var n) ? (n as Ref)?.Target : null)
                yield return p;
        }
        var limbs = (List<object?>)skeletal["limbs"]!;
        var head = (limbs[0] as Ref)?.Target;
        return Chain(skeletal["body"]).Concat(limbs.SelectMany(Chain))
            .Concat(head != null ? ((List<object?>)head["parts"]!).SelectMany(Chain) : []);
    }

    void AgentPayload(Rec a, string cls)
    {
        Agent(a);
        if (cls is "SimpleAgent" or "PointerAgent") F(a, "simple", Point);
        if (cls is "CompoundAgent" or "Vehicle") { F(a, "parts", Objs); Ints(a, "cc8"); }
        if (cls == "Vehicle")
            F(a, "vehicle", Record(v =>
            {
                F(v, "cabin", FloatsN(4));
                Ints(v, "ce0");
                F(v, "passengers", Objs);
                Ints(v, "ce4 ce8");
            }));
        if (cls == "PointerAgent")
            F(a, "pointer", Record(p =>
            {
                F(p, "hotspot", Vec2);
                Ints(p, "cc8");
                F(p, "objs", Times(3, Obj));
                F(p, "h1", Obj);
                Ints(p, "cdc");
                F(p, "h2", Obj);
                Ints(p, "ce4");
                F(p, "u8_cc9", Byte);
                F(p, "u16_ce6", UShort);
                F(p, "name", Str);
            }));
    }

    void Vm(Rec v)
    {
        Ints(v, "ip instr state flag_5c");
        All(v, "targ ownr", Obj);
        if (V < 0x12) F(v, "from", o => new Var(Obj(_w == null ? null : ((Var)o!).Value), 0));    // an AgentHandle then, not a CAOSVar
        else F(v, "from", CaosVar);
        All(v, "it obj_60", Obj);
        Ints(v, "x84");
        All(v, "p1 p2", CaosVar);
        F(v, "script", Obj);
        F(v, "stack", IntList);
        F(v, "enum_agents", Objs);
        if (V > 0x25) F(v, "strings", Strings);
        F(v, "va", ListOf(CaosVar));
        if (Len(v["va"]) != 100) throw new InvalidDataException("expected 100 VA variables");
        F(v, "blocked_on", Str);
    }

    // ----------------------------------------------------------- parts, images, cameras, ports

    void CompoundPart(Rec p)
    {
        F(p, "rel_pos", Vec2);
        Ints(p, "rel_plane");
        All(p, "entity agent", Obj);
        Ints(p, "pixel_perfect cloned");
    }

    void ClonedPart(Rec p) { CompoundPart(p); F(p, "cloned_image", Obj); }

    void TextPart(Rec t)
    {
        ClonedPart(t);
        F(t, "attributes", IntsN(7));
        All(t, "text font", Str);
        F(t, "lines", ListOf(Ints3));
        F(t, "pages", ListOf(Point));
        Ints(t, "current_page");
        F(t, "raw_text", Str);
    }

    object? ByteList(object? v)    // a count, then bytes
    {
        var have = (byte[]?)v;
        int n = Count(have?.Length ?? 0);
        return Bytes(n)(have);
    }

    void EntityImage(Rec e)
    {
        Ints(e, "plane");
        F(e, "position", Point);
        Ints(e, "camera_shy");
        F(e, "sprite", Path);
        Ints(e, V > 0x15 ? "absolute_base current_image pose_base image_count base_image init_x40 link_ok clone_base clone_plane"
                         : "absolute_base current_image pose_base image_count base_image init_x40 link_ok");
        F(e, "overlay_sprite", Path);
        Ints(e, "overlay_index");
        F(e, "anim", IntsN(100));
        Ints(e, V > 0x18 ? "anim_length anim_pos frame_rate frame_counter width height linked alpha_on alpha"
                         : "anim_length anim_pos frame_rate frame_counter width height linked");
    }

    void ClonedImage(Rec e)
    {
        EntityImage(e);
        F(e, "clone_of", Path);
        Ints(e, "gallery_base flags");
        F(e, "frames", ListOf(Record(f =>
        {
            Ints(f, "w h x28");
            F(f, "pos", Point);
            F(f, "pixels", Bytes(checked((int)f["w"]! * (int)f["h"]! * 2)));
        })));
    }

    void Camera(Rec c)
    {
        Ints(c, "interest_level");
        All(c, "pan_step pan_remaining pan_moved", Point);
        Ints(c, "unused_1c unused_20 display_width display_height");
        F(c, "view_area", IntsN(4));
        F(c, "view_position", Point);
        F(c, "track", Obj);
        Ints(c, "track_x_percent track_y_percent track_style track_in_rect");
        F(c, "track_check_view", Point);
        Ints(c, "track_metaroom track_transition middle_dragging drag_x drag_y");
        F(c, "keep_up_with", Obj);
        Ints(c, "scroll_speed_x scroll_speed_y scroll_index_x scroll_index_y scroll_dir_x scroll_dir_y metaroom_change_pending disabled");
        C view = Record(v => { All(v, "a b", Point); F(v, "ints", IntsN(4)); });
        F(c, "view1", view);
        F(c, "background", Path);
        F(c, "view2", view);
        F(c, "background2", Path);
    }

    void Port(Rec p)
    {
        All(p, "name description", Str);
        F(p, "owner", Obj);
        F(p, "rel_pos", Vec2);
    }

    // ----------------------------------------------------------- creatures

    void Faculty(Rec f) => Ints(f, "active");

    void SkeletalCreature(Rec c)
    {
        F(c, "agent", Record(Agent));
        Ints(c, "every_tick holding_hands");
        All(c, "mother_moniker father_moniker", Str);
        F(c, "body_parts", Times(17, Record(p => Ints(p, "variant species base_image"))));
        F(c, "body", Obj);
        F(c, "limbs", Times(6, Obj));
        All(c, "direction down_leg", Byte);
        All(c, "down_foot up_foot", Vec2);
        Ints(c, "normal_plane");
        F(c, "committed_up_foot", Vec2);
        All(c, "current_pose target_pose", Bytes(16));
        F(c, "animation", Bytes(0x5c));
        Ints(c, "animation_pos");
        F(c, "bound", FloatsN(4));
        F(c, "extreme_points", Times(6, Vec2));
        All(c, "facial_expression head_state", Byte);
        Ints(c, "eye_state unused_1484 being_tracked");
        F(c, "poses", Times(256, Bytes(16)));
        F(c, "gaits", Times(16, Bytes(0x5c)));
        Targets(c, "muscle_energy_used slope_up slope_down");
        Target(c, "gait_loci", 16);
        F(c, "it_agent", Obj);
        Ints(c, "introspective");
        F(c, "it_position", Vec2);
        Ints(c, "uninitialised_2a9c camera_shy near_pointer");
        F(c, "committed_up_foot2", Vec2);
        Floats(c, "committed_top");
        F(c, "creature", Record(own => CreatureOwn(own, (int)((Rec)c["agent"]!)["c88"]!)));
    }

    void CreatureOwn(Rec c, int c88)
    {
        if ((c88 & 0x40) != 0x40)
        {
            All(c, "mother_moniker father_moniker", Str);
            Ints(c, "being_tracked");
            F(c, "it_agent", Obj);
            Ints(c, "introspective");
            F(c, "it_position", Vec2);
        }
        Targets(c, "invalid_locus");
        Target(c, "drives", 20);
        Targets(c, "permanently_active air_quality crowdedness");
        Target(c, "floating", 32);
        F(c, "faculties", Times(9, Obj));
    }

    C SvRule => Times(16, Tup(Int, Int, Int, Float));

    void BrainComponent(Rec b)
    {
        Ints(b, "id update_time is_tract run_init_always initialised");
        All(b, "init_rule update_rule", SvRule);
    }

    void Brain(Rec b)
    {
        Faculty(b);
        All(b, "lobes tracts components", Objs);
        Ints(b, "processing_instincts");
        F(b, "instincts", Objs);
        Ints(b, "knowledge_drive");
        F(b, "knowledge", ListOf(Tup(Int, Int, Float)));
        if (V > 0x23) Ints(b, "active_again");
    }

    void Lobe(Rec l)
    {
        BrainComponent(l);
        Ints(l, "winner token tissue");
        F(l, "neurons", ListOf(Record(n => { Ints(n, "id"); Target(n, "states", 8); })));
        Ints(l, "x y width height");
        F(l, "colour", Ints3);
        F(l, "name", Fixed(5));
        F(l, "inputs", FloatsN(checked((int)l["width"]! * (int)l["height"]!)));
    }

    void Tract(Rec t)
    {
        BrainComponent(t);
        F(t, "name", Str);
        F(t, "src", Obj);
        Ints(t, "src_min src_max src_dendrites src_var");
        F(t, "dst", Obj);
        Ints(t, "dst_min dst_max dst_dendrites dst_var");
        F(t, "dendrites", ListOf(Record(d => { F(d, "weights", FloatsN(8)); Ints(d, "id src dst"); })));
        F(t, "weak_ids", IntList);
        Ints(t, "migrates random");
        All(t, "init_rule update_rule", SvRule);
        F(t, "reinforcement", Times(2, Record(x =>
        {
            Ints(x, "enabled");
            Floats(x, "threshold rate");
            F(x, "chemical", Byte);
        })));
    }

    void Instinct(Rec i)
    {
        F(i, "brain", Obj);
        F(i, "inputs", Times(3, Record(x => { Ints(x, "neuron"); F(x, "lobe", Str); })));
        Ints(i, "action drive");
        Floats(i, "reinforcement");
        Ints(i, "x50");
    }

    void Biochemistry(Rec b)
    {
        Faculty(b);
        F(b, "chemicals", Times(256, Record(c => Floats(c, "decay concentration"))));
        F(b, "neuroemitters", Times(128, Record(n =>
        {
            Floats(n, "sample_rate accumulator");
            F(n, "input_refs", Times(3, FloatRef));
            F(n, "outputs", Times(4, Tup(Int, Float)));
        })));
        Ints(b, "neuroemitter_count");
        F(b, "organs", Objs);
    }

    void Organ(Rec o)
    {
        Targets(o, "clock_rate life_force repair_factor injury");
        Floats(o, "biotick_start initial_life_force short_term_life_force long_term_life_force repair_rate energy_cost atp_damage");
        Ints(o, "energy_ok receptor_count");
        int groups = Count(_w == null ? 0 : Len(o["receptor_groups"]));
        int reactions = Count(_w == null ? 0 : Len(o["reactions"]));
        C half = Tup(Float, Int);
        F(o, "reactions", Times(reactions, Record(x =>
        {
            All(x, "r1 r2", half);
            Targets(x, "rate");
            All(x, "p1 p2", half);
        })));
        F(o, "receptor_groups", Times(groups, Objs));
        F(o, "emitters", ListOf(Record(e =>
        {
            Ints(e, "organ tissue locus chemical");
            Floats(e, "threshold rate gain");
            Ints(e, "flags");
            F(e, "locus_ref", FloatRef);
        })));
        F(o, "biochemistry", Obj);
    }

    void Receptor(Rec r)
    {
        Ints(r, "organ tissue locus chemical");
        Floats(r, "threshold nominal gain");
        Ints(r, "flags");
        F(r, "locus_ref", FloatRef);
        Ints(r, "clock_rate_receptor");
    }

    void Stimulus(Rec s)
    {
        Ints(s, "gene");
        F(s, "type", Short);
        Ints(s, "event");
        All(s, "from_ to", Obj);
        Floats(s, "noun_strength verb_strength");
        Ints(s, "noun verb");
        F(s, "sentence", Str);
        F(s, "features", Byte);
        F(s, "chemicals", Times(4, Tup(Int, Float)));
        Floats(s, "multiplier");
        Ints(s, "no_learning");
    }

    void Sensory(Rec s)
    {
        Faculty(s);
        F(s, "category_agents", Times(40, Obj));    // "Agent Categories"
        F(s, "stimuli", Times(99, Record(Stimulus)));
        F(s, "friends", Objs);
        F(s, "friend_monikers", Strings);
        F(s, "friend_last_seen", IntList);
        Ints(s, "added_friend_or_foe");
        if (V >= 0x14) F(s, "algorithms", IntList);
    }

    void Motor(Rec m)
    {
        Faculty(m);
        Ints(m, "attention decision involuntary_running forced_attention forced_decision");
        F(m, "involuntary", Times(8, Record(i => { F(i, "latency", Byte); Targets(i, "locus"); })));
        if (V > 0x24) Ints(m, "active_again");
    }

    void Linguistic(Rec l)
    {
        Faculty(l);
        F(l, "vocab", Times(7, ListOf(Record(w => { All(w, "word heard", Str); Floats(w, "strength"); Ints(w, "voice_loaded"); }))));
        Ints(l, "countdown");
        if (V < 0x23) return;    // the four values of the last command are the null command's instead
        Ints(l, "heard_verb heard_noun");
        Floats(l, "heard_verb_strength heard_noun_strength");
    }

    void Reproductive(Rec r)
    {
        Faculty(r);
        Ints(r, "is_fertile");
        Targets(r, "fertile pregnant become_fertile receptive mutation_chance mutation_degree");
    }

    void Expressive(Rec e)
    {
        Faculty(e);
        F(e, "expressions", Times(6, Record(x => { Floats(x, "weight"); F(x, "drives", FloatsN(20)); })));
    }

    void Life(Rec l)
    {
        Faculty(l);
        Targets(l, "asleep death_trigger");
        Target(l, "ageing_triggers", 7);
        Ints(l, "sex life_stage variant age_ticks");
        F(l, "state", UShort);
        Ints(l, "born");
    }

    void BodyPart(Rec p)
    {
        EntityImage(p);
        Ints(p, "angle pose clothes_part genus sex variant age unused_274");
        F(p, "overlay", Obj);
        F(p, "file_stem", Str);
        Ints(p, "part mirror");
    }

    void Limb(Rec p)
    {
        BodyPart(p);
        F(p, "angles", Times(16, Times(4, Byte)));
        F(p, "next", Obj);
    }

    void CreatureHead(Rec p)
    {
        Limb(p);
        F(p, "parts", Times(3, Obj));
        F(p, "direction", Byte);
        Ints(p, "hair head_image_count");
    }

    void Body(Rec p)
    {
        BodyPart(p);
        Ints(p, "pregnancy_stage");
        F(p, "joints", Times(6, Times(16, Times(2, Byte))));
    }

    void BodyPartOverlay(Rec o)
    {
        F(o, "image", Obj);
        F(o, "name", Str);
        F(o, "layers", V > 0x18 ? Times(4, Point) : IntsN(4));    // the second int of each pair from version 0x19
    }

    // ----------------------------------------------------------- dispatch

    void Payload(string cls, Rec r)
    {
        switch (cls)
        {
            case "MacroScript":
                Ints(r, "version");
                F(r, "classifier", IntsN(4));
                Ints(r, "lock_count");
                F(r, "code", ByteList);
                F(r, "debug", Obj);
                break;
            case "DebugInfo":
                F(r, "source", Str);
                F(r, "address_to_source", ListOf(Point));
                break;
            case "MetaRoom": MetaRoom(r); break;
            case "Room": Room(r); break;
            case "Door": Door(r); break;
            case "Link": Link(r); break;
            case "SimpleAgent" or "CompoundAgent" or "Vehicle" or "PointerAgent": AgentPayload(r, cls); break;
            case "CAOSMachine": Vm(r); break;
            case "CompoundPart": CompoundPart(r); break;
            case "CameraPart": CompoundPart(r); F(r, "camera", Obj); break;
            case "UIText":
                TextPart(r);
                Ints(r, "message");
                F(r, "cursor", Obj);
                Ints(r, "cursor_pos focus");
                break;
            case "UIFixedText": TextPart(r); break;
            case "UIButton":
                CompoundPart(r);
                Ints(r, "message pixel_hit");
                All(r, "anim hover_anim", v => Times(Count(Len(v)), Byte)(v));
                break;
            case "UIGraph":
                ClonedPart(r);
                F(r, "lines", ListOf(Record(l =>
                {
                    F(l, "rgb", Times(3, Byte));
                    Floats(l, "min max");
                    Ints(l, "next wrapped");
                    F(l, "values", ListOf(Float));
                })));
                Ints(r, "value_count");
                break;
            case "EntityImage": EntityImage(r); break;
            case "ClonedEntityImage": ClonedImage(r); break;
            case "EntityImageWithEmbeddedCamera": EntityImage(r); F(r, "camera", Obj); break;
            case "RemoteCamera":
                Camera(r);
                Ints(r, "surface_width surface_height");
                F(r, "sprite_rect", IntsN(4));
                Ints(r, "plane");
                Floats(r, "scale_x scale_y");
                break;
            case "InputPort":
                Port(r);
                Ints(r, "message");
                F(r, "connected_to", Obj);
                Ints(r, "glow");
                break;
            case "OutputPort": Port(r); F(r, "connections", Objs); break;
            case "SkeletalCreature": SkeletalCreature(r); break;
            case "Brain": Brain(r); break;
            case "Lobe": Lobe(r); break;
            case "Tract": Tract(r); break;
            case "Instinct": Instinct(r); break;
            case "Biochemistry": Biochemistry(r); break;
            case "Organ": Organ(r); break;
            case "Receptor": Receptor(r); break;
            case "SensoryFaculty": Sensory(r); break;
            case "MotorFaculty": Motor(r); break;
            case "LinguisticFaculty": Linguistic(r); break;
            case "ReproductiveFaculty": Reproductive(r); break;
            case "ExpressiveFaculty": Expressive(r); break;
            case "MusicFaculty": Faculty(r); break;
            case "LifeFaculty": Life(r); break;
            case "Body": Body(r); break;
            case "Limb": Limb(r); break;
            case "CreatureHead": CreatureHead(r); break;
            case "BodyPartOverlay": BodyPartOverlay(r); break;
            default: throw new InvalidDataException($"no reader for class {cls} at 0x{_p:x}");
        }
    }

    // ----------------------------------------------------------- debug view

    /// <summary>{"world", "objects"}, the tree the separate format reader gives.</summary>
    public JsonObject ToJson() => new()
    {
        ["world"] = Json(World),
        ["objects"] = new JsonArray(Objects.Select(Json).ToArray()),
    };

    static JsonNode? Json(object? v) => v switch
    {
        null => null,
        int i => JsonValue.Create(i),
        float f => float.IsFinite(f) ? JsonValue.Create((double)f) : JsonValue.Create(f.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        string s => JsonValue.Create(s),
        byte[] b => new JsonObject { ["bytes"] = b.Length },
        FixedText t => JsonValue.Create(t.Chars.TrimEnd('\0')),
        Var x => Json(x.Read),
        FloatPtr p => JsonValue.Create(p.Id),
        Ref { Special: -3 } => new JsonArray("raw"),
        Ref { Special: -4 } => new JsonArray("root"),
        Ref { IsNew: true } r => new JsonArray("new", (int)r.Target!["_id"]!, (string)r.Target["_class"]!),
        Ref r => new JsonArray("ref", (int)r.Target!["_id"]!),
        Rec r => new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, Json(kv.Value)))),
        List<object?> l => new JsonArray(l.Select(Json).ToArray()),
        _ => throw new InvalidDataException(v.GetType().Name),
    };
}
