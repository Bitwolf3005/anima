using Anima.C2E.Caos;
using System.Globalization;
using System.Text.Json;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;

namespace Anima.C2E.Game;

/// <summary>
/// The world's <see cref="SaveFile"/> records: the world header (<see cref="Header"/>), the map
/// (Map, MetaRoom, Room, Door, Link: the world's <see cref="MapBuilder"/> gives the fixed geometry and, in
/// <see cref="MapBuilder.SaveKept"/>, what only a save keeps; the world's rooms and CA doors what changes as it runs),
/// the agents and their ports and script machines.
/// </summary>
public static class WorldSave
{
    public static Rec Map(C2EWorld w)
    {
        w.MapEditor.SyncIfDirty();
        var mb = w.MapEditor.Builder ?? throw new InvalidOperationException("the world has no map");
        var ds = mb.SaveKept(w);
        var byId = w.Rooms.ToDictionary(r => r.MapId);

        // CaDoors starts with the links, then the two-room doors, each in the builder's order (MapEditor.Sync)
        int ca = 0;
        CaDoor Next() => w.CaDoors[ca++];
        var links = new List<object?>();
        void AddLink(int a, int b, int perm, float distance, float wa, float wb) =>
            links.Add(New("Link", ("rooms", new List<object?> { a, b }), ("strength", perm),
                ("distance", distance), ("x10", wa), ("x14", wb)));
        foreach (var l in mb.Links)                 // also the links DELR leaves behind, which CaDoors lacks
        {
            if (byId.ContainsKey(l.RoomA) && byId.ContainsKey(l.RoomB)) { var d = Next(); AddLink(l.RoomA, l.RoomB, d.Perm, d.Length, d.WA, d.WB); }
            else AddLink(l.RoomA, l.RoomB, l.Perm, l.Length, l.WA, l.WB);
        }
        var doors = new List<object?>();
        var doorRec = new Dictionary<Door, object?>(ReferenceEqualityComparer.Instance);
        foreach (var e in mb.AllDoors)
        {
            int n = (e.RoomA >= 0 ? 1 : 0) + (e.RoomB >= 0 ? 1 : 0);
            var live = n == 2 ? Next() : null;
            var wall = ds.Walls[doors.Count];
            var rec = New("Door", ("horizontal", e.Horizontal),
                ("permeability", live?.Perm ?? e.Perm), ("n_rooms", n), ("rooms", Ints([e.RoomA, e.RoomB])),
                ("start", Floats([e.Sx, e.Sy])), ("end", Floats([e.Ex, e.Ey])), ("vec", Floats([e.Dx, e.Dy])),
                ("length", e.Length),
                ("line", new List<object?> { Floats([e.BoxX0, e.BoxY0]), Floats([e.BoxX1, e.BoxY1]) }),
                ("x44", live?.WA ?? wall[0]), ("x48", live?.WB ?? wall[1]));
            doors.Add(rec);
            doorRec[e] = rec;
        }
        if (ca != w.CaDoors.Count) throw new InvalidDataException($"{w.CaDoors.Count} CA doors, the map has {ca}");
        List<object?> DoorRefs(List<Door> list) => list.Where(doorRec.ContainsKey).Select(d => doorRec[d]).ToList();
        object? DoorRef(Door? d) => d != null ? doorRec.GetValueOrDefault(d) : null;

        var rooms = Slots(ds.LastRoom + 1);
        foreach (var e in mb.Rooms.Values.OrderBy(r => r.MapId))
        {
            int id = e.MapId;
            var r = byId[id];
            List<object?> fl = Floats([e.Xl, e.Ybl]), fr = Floats([e.Xr, e.Ybr]), cl = Floats([e.Xl, e.Ytl]), cr = Floats([e.Xr, e.Ytr]);
            static List<object?> Sub(List<object?> a, List<object?> b) =>
                new() { (float)a[0]! - (float)b[0]!, (float)a[1]! - (float)b[1]! };
            var x = ds.Rooms[id];
            rooms[id] = New("Room", ("id", id), ("metaroom", e.Metaroom),
                ("floor_left", fl), ("floor_right", fr), ("floor_vec", Sub(fr, fl)),
                ("ceiling_left", cl), ("ceiling_right", cr), ("ceiling_vec", Sub(cr, cl)),
                ("centre", Floats([e.Cx, e.Cy])),
                ("bbox_top_left", Floats([e.BoxX0, e.BoxY0])), ("bbox_bottom_right", Floats([e.BoxX1, e.BoxY1])),
                ("xcc", x.Xcc),
                ("doors", Fields(("all", DoorRefs(e.Doors)), ("floor", DoorRefs(e.Floor)),
                    ("ceiling", DoorRefs(e.Ceiling)), ("left", DoorRefs(e.Left)),
                    ("right", DoorRefs(e.Right)))),
                ("neighbours", Fields(("left", Ints(e.Side[0])), ("right", Ints(e.Side[1])), ("up", Ints(e.Side[2])),
                    ("down", Ints(e.Side[3])), ("all", Ints(e.Nb)))),
                ("type", r.Type),
                // a navigable CA's saved value is the emission sum E (LoadMap)
                ("ca", Enumerable.Range(0, 20).Select(k => (object?)new List<object?>
                    { Automata.IsNavigable(k) ? r.Emission[k] : r.Ca[k], r.CaPrev[k], r.CaPrev2[k] }).ToList()),
                ("x1c4", new List<object?> { x.CaNew, r.CaInput, r.WSum, r.Perimeter }),
                ("music", w.RoomTrack.GetValueOrDefault(id, "")),
                ("x1e4", new List<object?> { e.LeftN, e.RightN }),
                ("obj_1ec", DoorRef(e.LDoor)), ("obj_1f0", DoorRef(e.RDoor)),
                // a room's links, as indices into the list
                ("links", Enumerable.Range(0, mb.Links.Count).Where(i => mb.Links[i].RoomA == id || mb.Links[i].RoomB == id)
                    .Select(i => links[i]).ToList()));
        }

        var metarooms = Slots(ds.LastMetaroom + 1);
        var order = new List<object?>();
        foreach (var (id, e) in mb.OrderedMetas)
        {
            var x = ds.Metarooms[id];
            order.Add(id);
            metarooms[id] = New("MetaRoom", ("id", id), ("top_left", Floats([e.X, e.Y])),
                ("bottom_right", Floats([e.Right, e.Bottom])), ("x20", x.X20), ("x24", x.X24),
                ("rooms", Ints(x.Rooms)), ("backgrounds", x.Backgrounds.Select(s => (object?)s).ToList()),
                ("background", w.MetaroomBackground.GetValueOrDefault(id) ?? e.Background),
                ("music", w.MetaTrack.GetValueOrDefault(id, "")));
        }

        var m = Fields(("x4", ds.X4), ("x3e9c", ds.X3e9c),
            ("last_room", rooms.Count - 1), ("last_metaroom", metarooms.Count - 1), ("x3ea4", w.CurrentMetaroom),
            ("x4208", Bits(mb.Width)), ("x420c", Bits(mb.Height)),
            ("x4210", Bits(mb.Cell)), ("v4214", Floats(ds.V4214)),
            ("grid_w", mb.Gw), ("grid_h", mb.Gh),
            ("x5b24", (int)((w.CaPhase0 + w.Tick / 2) % 20)),       // the CA the next update takes
            ("rooms", rooms), ("free_room_ids?", Ints(ds.FreeIds)), ("metarooms", metarooms),
            ("int_41c8", order), ("doors", doors),
            ("grid", mb.Grid.Select(c => (object?)Ints(c)).ToList()),
            ("ca_rates", Enumerable.Range(0, 16).Select(t => (object?)Enumerable.Range(0, 20).Select(k =>
            {
                var (gain, loss, diff, sqrt) = w.CaRates[t * 20 + k];
                return (object?)new List<object?> { gain, loss, diff, sqrt };
            }).ToList()).ToList()),
            ("list_41d8", links), ("list_4200", new List<object?>()));
        return m;
    }

    /// <summary>The world record's own fields (World::Write), all but the map, the agent manager, the camera's remote
    /// camera list and keep_up_with (the pointer's image), and the modules (netbabel: agent references). <paramref name="agent"/> gives the record of a world
    /// agent by id (<see cref="Ref"/>). What the world doesn't simulate comes from <see cref="C2EWorld.SaveKept"/>.
    /// "main_camera" holds only the camera's fields.</summary>
    public static Rec Header(C2EWorld w, Func<long, Ref?> agent, SaveScripts? shared = null)
    {
        if (w.SaveKept.Length == 0) throw new NotSupportedException("WorldSave.Header: a world not loaded from a DS save");
        using var doc = JsonDocument.Parse(w.SaveKept);
        var kept = doc.RootElement;
        var cw = w.Caos!.World;
        var view = w.Cameras.Main ?? throw new NotSupportedException("WorldSave.Header: a world with no camera");

        Var V(CaosVar v) => Variable(v, agent);
        Rec Message(CaosMessage m, int time) => Fields(("from_", V(CaosVar.Of(m.From))), ("to", agent(((ICaosAgent)m.To).Unid)),
            ("message", m.Message), ("p1", V(m.P1)), ("p2", V(m.P2)), ("time", time));
        static Rec Sorted<T>(IEnumerable<KeyValuePair<string, T>> items, Func<string, T, object?> value) =>
            Fields(items.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => (kv.Key, value(kv.Key, kv.Value))).ToArray());

        shared ??= new SaveScripts();
        var scripts = cw.Scriptorium.Slots.Select(s => (object?)(s == null ? null : shared.Of(s))).ToList();

        var histories = Sorted(w.Histories, (moniker, events) => History(w, moniker));

        var kc = kept.GetProperty("camera");
        var camera = new Rec();
        foreach (var k in SaveExport.KeptCamera.Split(' ')) camera[k] = Value(kc.GetProperty(k));
        CameraFields(camera, view, agent);
        camera["remote_cameras"] = w.Cameras.RemoteList.Select(c => (object?)shared.Slot("camera", c.Agent, c.Part)).ToList();
        camera["keep_up_with"] = kc.TryGetProperty("keeps_pointer", out var keeps) && keeps.GetInt32() != 0
            ? shared.Slot("image", C2EWorld.HandId) : null;

        return Fields(
            ("name", kept.GetProperty("name").GetString()!), ("zero", kept.GetProperty("zero").GetInt32()),
            ("tints", Value(kept.GetProperty("tints"))),
            ("scriptorium", Fields(("version", 0), ("scripts", scripts))),
            ("seasons", w.Calendar.Seasons), ("days_per_season", w.Calendar.DaysPerSeason), ("day_minutes", w.Calendar.DayMinutes),
            ("days_per_year", w.Calendar.DaysPerYear), ("world_tick", (int)w.Tick), ("paused", w.WorldPaused ? 1 : 0),
            ("selected_creature", w.SelectedCreature == 0 ? null : agent(w.SelectedCreature)),
            ("game_vars", Sorted(cw.Game, (_, v) => V(v))),
            ("installed_folders", w.InstalledFolders.Select(f => (object?)f).ToList()),
            ("messages", Fields(("delayed", cw.DelayedMessages.Select(m => (object?)Message(m, m.Due)).ToList()),
                ("immediate", cw.ImmediateMessages.Select(m => (object?)Message(m, 0)).ToList()))),
            ("x7b5c", kept.GetProperty("x7b5c").GetInt32()), ("file_lists", Value(kept.GetProperty("file_lists"))),
            ("strings", w.PorchFiles.Select(f => (object?)f).ToList()), ("world_uid", w.WorldUid), ("histories", histories),
            ("main_camera", camera));
    }

    // the flag byte (CAOSVar +4, "reads as 0 next time") isn't modelled: we clear at once
    internal static Var Variable(CaosVar v, Func<long, Ref?> agent) => v.Type switch
    {
        CaosType.Int => new Var(v.Int, 0), CaosType.Float => new Var(v.Float, 0), CaosType.String => new Var(v.String, 0),
        _ => new Var(v.Agent is { } a ? agent(a.Unid) : null, 0),
    };

    // Voice::Write as the agent constructor leaves it: 81 zeros, then 32 pairs (0, 1) (as in saves DS itself wrote)
    internal static List<object?> NewVoice() => Enumerable.Range(0, 3 * 27 + 32 * 2).Select(i => (object?)(i >= 81 && i % 2 == 0 ? 1 : 0)).ToList();

    // +C88, the type bits the constructors set (Agent 1, SimpleAgent 3, ...): GetAgentReference throws on bit 0 clear,
    // so DS can't load a record without them
    internal static int TypeBits(Anima.C2E.World.Agent a) => Class(a) switch
    {
        "SimpleAgent" => 3, "CompoundAgent" => 9, "Vehicle" => 25, "PointerAgent" => 7, _ => 97,
    };

    /// <summary>An agent's record: Agent::Write and what its class adds, ports included. What the world doesn't simulate comes from <see cref="ScriptedAgent.SaveKept"/> (an agent made here has
    /// none: zeros, but for +C88 and +C1C as the constructors set them). The Rec's "rooms_ac8" is the machine stack.</summary>
    public static Rec Agent(C2EWorld w, Anima.C2E.World.Agent a, Func<long, Ref?> agent, SaveScripts shared)
    {
        var sa = a.Caos ?? throw new NotSupportedException($"WorldSave.Agent: agent {a.Id} has no CAOS side");
        using var doc = JsonDocument.Parse(sa.SaveKept.Length > 0 ? sa.SaveKept : "{}");
        var kept = doc.RootElement;
        object? Kept(string key, object? otherwise) => kept.TryGetProperty(key, out var e) ? Value(e) : otherwise;
        int KeptInt(string key, int otherwise = 0) => (int)Kept(key, otherwise)!;
        List<object?> KeptList(string key, int n) =>
            (List<object?>)Kept(key, Enumerable.Repeat<object?>(0, n).ToList())!;
        static List<object?> L(params object?[] v) => v.ToList();
        List<object?> Genomes() => a.Egg != null ? L("", a.Egg.Moniker)
            : a.Kind == Kind.Creature && w.Creatures.TryGetValue(a.Id, out var made) ? L(made.State.Moniker) : L();
        static int B(float f) => BitConverter.SingleToInt32Bits(f);
        Ref? A(long id) => id != 0 && w.Get(id) is { Garbage: false } ? agent(id) : null;
        Var V(CaosVar v) => Variable(v, agent);

        long id = a.Kind == Kind.Hand ? w.PointerUnid : a.Id;
        // +B74 the carrier, +B78 what it carries (not a vehicle's passengers, which are the vehicle's own list)
        long held = a.Kind == Kind.Creature && w.Bodies.TryGetValue(a.Id, out var body) ? body.Held
            : sa.A.Vehicle != null ? 0 : w.Agents.FirstOrDefault(o => !o.Garbage && o.Carrier == a.Id)?.Id ?? 0;

        List<object?> Points(string key, Dictionary<int, (int X, int Y)> d)
        {
            int n = KeptInt(key, a.Caos!.A.Parts.TryGetValue(0, out var p0) ? p0.CountMade : a.HandPoses);
            return Enumerable.Range(0, n).Select(k => d.TryGetValue(k, out var q) || d.TryGetValue(-1, out q)
                ? (object?)L((float)q.X, (float)q.Y) : L(-1f, -1f)).ToList();
        }

        var names = sa.Names.Select(n => (object?)L(
            V(n.Key.Length > 0 && n.Key[0] == '\u0001' ? CaosVar.Of(int.Parse(n.Key[1..], CultureInfo.InvariantCulture))
              : n.Key.Length > 0 && n.Key[0] == '\u0002' ? CaosVar.Of(float.Parse(n.Key[1..], CultureInfo.InvariantCulture))
              : CaosVar.Of(n.Key)),
            V(n.Value))).ToList();

        var c80 = KeptList("c80", 5).ToList();
        var sound = new byte[4];
        System.Text.Encoding.Latin1.GetBytes(a.SoundName.AsSpan(0, Math.Min(4, a.SoundName.Length)), sound);
        (c80[3], c80[4]) = (BitConverter.ToInt32(sound), a.SoundLoop ? 1 : 0);
        (c80[0], c80[1]) = (a.HighlightDrawn ? 1 : 0, a.Mirrored ? 1 : 0);        // +0xC80, +0xC81 (MIRA)
        var c3c = a.EmitRoom >= 0 ? w.Rooms[a.EmitRoom].MapId : KeptInt("c3c", -1);
        // CATO may have run since the load; a default category keeps the save's value only if that said the same
        int cato = a.Category != C2EWorld.CategoryFor(a.Family, a.Genus) ? a.Category
            : KeptInt("cato", -1) == a.Category ? a.Category : -1;

        // DS sets the core size (+C68/+C6C) only in SetWidth/SetHeight and the core position (+BC4) only in MoveTo,
        // so an agent that hasn't been resized or moved since the load keeps what it had (often zeros)
        bool Same(string key, float x, float y) => kept.TryGetProperty(key, out var e) && e[0].GetInt32() == B(x) && e[1].GetInt32() == B(y);
        float x = (float)a.X, y = (float)a.Y, width = (float)a.W, height = (float)a.H;
        var core = L(B(a.CoreW), B(a.CoreH));                    // the stored core size (Agent.W/H setters, CORE)
        var corePos = Same("pos", x, y) ? KeptList("bc4", 2).Select(v => (object?)BitConverter.Int32BitsToSingle((int)v!)).ToList() : L(x + a.CoreB, y + a.CoreA);
        bool still = a.Vx == 0 && a.Vy == 0 && a.Accg == 0;      // SaveImport: such an agent isn't Moving either way

        var record = Fields(
            ("version", KeptInt("version")), ("unid?_b70", (int)id), ("a90", a.UpdateCount),
            ("classifier", L(a.Family, a.Genus, a.Species, KeptInt("event"))),
            ("attr", a.Attr), ("bhvr", a.Bhvr), ("b6c", w.GetMovementStatus(a.Id)), ("b7c", KeptInt("b7c")),
            ("paused", a.Paused ? 0 : 1), ("imsk", a.Imsk), ("b5c", sa.Scripts.TimerCount), ("tick", sa.Scripts.TimerPeriod),
            ("clac?_c18", sa.A.Clac), ("handle_b78", A(held)), ("handle_b74", A(a.Carrier)), ("rnge", sa.A.Range),
            ("c4c", a.InvalidPosition ? 1 : 0), ("x18", L(a.Highlighted ? 1 : 0, a.HighlightRed, a.HighlightGreen, a.HighlightBlue)),
            ("vec_b24", Points("points_b24", sa.A.HandlePoints)), ("vec_b34", Points("points_b34", sa.A.PickupPoints)),
            ("position", L((float)a.X, (float)a.Y)), ("float_pos", L(a.FloatX, a.FloatY)), ("vec_bb8", L((float)a.Vx, (float)a.Vy)),
            ("elas", a.ElasN), ("fric", a.FricN), ("bf8", B((float)a.Fric)), ("bfc", B((float)a.Elas)), ("c00", B((float)a.Aero)),
            ("aero", a.AeroN), ("perm", a.Perm), ("accg", (float)a.Accg), ("c10", a.Moving ? 0 : still ? KeptInt("c10", 1) : 1), ("c14", a.Wall),
            ("handle_bdc", A(sa.A.FloatWith)),
            ("handles_be0", KeptList("handles_be0", 0).Select(u => (object?)A((int)u!)).ToList()),
            ("c2c_c3c", L(a.Ca, B(a.CaRate), Automata.IsNavigable(a.Ca) ? 1 : 0, a.EmitCa, B(a.EmitRate), a.EmitRoom >= 0 ? 1 : 0, c3c)),
            ("c48", a.CaState), ("c54", sa.A.PixelPerfect ? 1 : 0), ("clac?_c1c", sa.A.ClickState),
            ("c20", sa.A.ClickCycle.Select(c => (object?)c).ToList()),
            ("rooms_ac8", Machines(sa.Scripts, agent, shared)), ("rooms_af8", new List<object?>()),
            ("ports_in", InputPorts(w, a, agent, shared)), ("ports_out", OutputPorts(w, a, agent, shared)),
            ("ov", sa.OV.Select(v => (object?)V(v)).ToList()), ("name_vars", names), // a made agent's genome slots: a creature's own in slot 0, an egg's child in slot 1 (SaveImport)
            ("genomes", Kept("genomes", Genomes())),
            ("c88", KeptInt("c88", TypeBits(a))),("voice", a.VoiceName.Length > 0 && w.Voices.Of(a) is { } voice ? voice.ToSave() : Kept("voice", NewVoice())), ("b7d", a.Dying ? 1 : 0),
            ("width", (float)a.W), ("height", (float)a.H),
            ("c80_c5c", c80.Concat(L(B(a.LastW), B(a.LastH))).ToList()),
            ("presence", SaveFile.ParsePresence(a.PresenceBytes())),
            // +CB0 CATO, +C68/+C6C and +BC4 the core size and position
            ("c83_c6c", L(KeptInt("c83"), cato, core[0], core[1])),
            ("vec_bc4", corePos),
            ("box_c70", L(a.CoreA, a.CoreB, a.CoreC, a.CoreD)),
            ("bc0", (KeptInt("bc0") & ~0xFF) | (a.ShowCore ? 1 : 0)),("trailer", KeptInt("trailer")));

        if (a.Kind == Kind.Hand && kept.TryGetProperty("hand", out var hand))
        {
            foreach (var p in hand.EnumerateObject()) record[p.Name] = Value(p.Value);
            var f = KeptList("hand_floats", 3).Select(v => (object?)BitConverter.Int32BitsToSingle((int)v!)).ToList();
            (record["accg"], record["width"], record["height"]) = (f[0], f[1], f[2]);
            var cc = (List<object?>)record["c83_c6c"]!;
            (cc[2], cc[3]) = (KeptList("c68", 2)[0], KeptList("c68", 2)[1]);
            record["c80_c5c"] = c80.Concat(KeptList("hand_last", 2)).ToList();
            record["presence"] = SaveFile.ParsePresence(Convert.FromHexString(kept.GetProperty("hand_presence").GetString()!));
        }
        Payload(w, a, record, kept, agent, shared);
        return record;
    }

    /// <summary>An agent's machines, bottom to top (CAOSMachine::Write @004C9150). A stopped machine's instruction
    /// start and VAs are leftovers nothing reads; they are written empty, and so is the agent's pool
    /// of free machines.</summary>
    public static List<object?> Machines(AgentScripts scripts, Func<long, Ref?> agent, SaveScripts shared)
    {
        Ref? A(ICaosAgent? a) => a is { Alive: true } ? agent(a.Unid) : null;
        return scripts.Machines.Select(m =>
        {
            bool on = m.State != CaosMachine.RunState.Stopped;
            return (object?)New("CAOSMachine",
                ("ip", on ? m.Ip : 0), ("instr", on ? m.OpIp : 0), ("state", (int)m.State), ("flag_5c", m.Lock ? 1 : 0),
                ("targ", A(m.Targ)), ("ownr", A(m.Owner)), ("from", Variable(m.From, agent)), ("it", A(m.It)),
                ("obj_60", m.CamAgent is ScriptedAgent { Alive: true } c && c.A.Parts.TryGetValue(m.CamPart, out var cp) && cp.Camera != null
                    ? shared.Slot("camera", c.A.Id, m.CamPart) : null), ("x84", m.Part), ("p1", Variable(m.P1, agent)), ("p2", Variable(m.P2, agent)),
                ("script", on ? shared.Of(m.Script!) : null),
                ("stack", m.Ints.Select(i => (object?)i).ToList()),
                ("enum_agents", m.Handles.Select(h => (object?)A(h)).ToList()),
                ("strings", new List<object?>()),
                ("va", m.VA.Select(v => (object?)Variable(v, agent)).ToList()),
                // not blocked: command 0's name (DOIF)
                ("blocked_on", m.Vm.Syntax.ById(CaosSyntax.Commands, m.State == CaosMachine.RunState.Blocked ? m.Opcode : 0)!.Name));
        }).ToList();
    }

    /// <summary>A kept field's JSON back to the record values (ints, strings, lists, records).</summary>
    internal static object? Value(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => e.GetInt32(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Array => e.EnumerateArray().Select(Value).ToList(),
        JsonValueKind.Object => Fields(e.EnumerateObject().Select(p => (p.Name, Value(p.Value))).ToArray()),
        _ => null,
    };

    // one record per port: an input names its output, an output lists its inputs
    internal static Ref PortSlot(SaveScripts shared, string kind, Port p, C2EWorld w, Func<long, Ref?> agent)
    {
        var ports = w.Get(p.Owner)!.Ports!;
        return shared.Slot(kind, p.Owner, p is InputPort i ? ports.Inputs.IndexOf(i) : ports.Outputs.IndexOf((OutputPort)p));
    }

    internal static Ref Fill(Ref slot, string cls, Port p, Func<long, Ref?> agent, params (string Key, object? Value)[] more)
    {
        var r = slot.Target!;
        (r["_class"], r["name"], r["description"]) = (cls, p.Name, p.Description);
        (r["owner"], r["rel_pos"]) = (agent(p.Owner), new List<object?> { p.X, p.Y });
        foreach (var (k, v) in more) r[k] = v;
        return slot;
    }

    internal static List<object?> InputPorts(C2EWorld w, Anima.C2E.World.Agent a, Func<long, Ref?> agent, SaveScripts shared) =>
        a.Ports?.Inputs.Select(p => p == null ? null : (object?)Fill(PortSlot(shared, "in", p, w, agent), "InputPort", p, agent,
            ("message", p.Message), ("connected_to", p.From is { } o ? PortSlot(shared, "out", o, w, agent) : null),
            ("glow", p.Countdown))).ToList() ?? new();

    internal static List<object?> OutputPorts(C2EWorld w, Anima.C2E.World.Agent a, Func<long, Ref?> agent, SaveScripts shared) =>
        a.Ports?.Outputs.Select(p => p == null ? null : (object?)Fill(PortSlot(shared, "out", p, w, agent), "OutputPort", p, agent,
            ("connections", p.Listeners.Select(l => (object?)PortSlot(shared, "in", l, w, agent)).ToList()))).ToList() ?? new();

    /// <summary>The whole save from a world that has run. <paramref name="template"/> is the C2E save the world was loaded
    /// from; what is still taken from it: the header text, archive_version, what the world doesn't model of the loaded
    /// creatures' records (<see cref="Creature"/>), the agent manager's creature list, smell categories and deferred scripts, and the netbabel module.
    /// A creature born since the load is built with no template.</summary>
    public static SaveFile World(C2EWorld w, SaveFile template, SaveScripts shared)
    {
        // the loaded agents by UNID; a creature's agent fields are in a sub-record
        var loaded = ((List<object?>)((Rec)template.World["agent_manager"]!)["agents"]!).OfType<List<object?>>()
            .Where(e => e[1] != null).ToDictionary(e => (long)(int)e[0]!, e => ((Ref)e[1]!).Target!);
        var live = w.Agents.Where(a => !a.Garbage).ToList();
        long Unid(Anima.C2E.World.Agent a) => a.Kind == Kind.Hand ? w.PointerUnid : a.Id;

        // one empty record per live agent, so the references exist before the records are filled
        var refs = live.ToDictionary(Unid, a => New(Class(a)));
        Ref? Agent(long id) => refs.GetValueOrDefault(id == C2EWorld.HandId ? w.PointerUnid : id);

        // what is copied from the template points at the new records (or at nothing, if the agent has gone)
        var copies = new Dictionary<Rec, Rec>(ReferenceEqualityComparer.Instance);
        var agentOf = loaded.ToDictionary(p => p.Value, p => p.Key, (IEqualityComparer<Rec>)ReferenceEqualityComparer.Instance);
        object? Copy(object? v) => v switch
        {
            Ref { Target: { } t } => agentOf.TryGetValue(t, out long u) ? refs.GetValueOrDefault(u) : new Ref(CopyRec(t), true),
            Rec r => CopyRec(r),
            List<object?> l => l.Select(Copy).ToList(),
            Var x => new Var(Copy(x.Value), x.Flag),
            FloatPtr x => x.Owner == null ? x : x with { Owner = CopyRec(x.Owner) },
            _ => v,
        };
        Rec CopyRec(Rec r)
        {
            if (copies.TryGetValue(r, out var c)) return c;
            copies[r] = c = new Rec();
            foreach (var (k, v) in r) c[k] = Copy(v);
            return c;
        }

        foreach (var a in live)
        {
            long unid = Unid(a);
            var record = refs[unid].Target!;
            if (loaded.TryGetValue(unid, out var old) && (string)old["_class"]! != (string)record["_class"]!)
                throw new InvalidDataException($"agent {unid}: a {old["_class"]} in the save, now a {record["_class"]}");
            if (a.Kind == Kind.Creature && old == null)
            {   // born since the load: no template record
                record["agent"] = new Rec();
                foreach (var (k, v) in WorldSave.Agent(w, a, Agent, shared)) ((Rec)record["agent"]!)[k] = v;
                BlankCreature(record);
                Creature(w, a.Id, record, Agent);
            }
            else if (a.Kind == Kind.Creature)
            {
                copies[old!] = record;     // float refs name the record itself (the gait loci)
                foreach (var (k, v) in old!) if (k != "agent") record[k] = Copy(v);
                var inner = CopyRec((Rec)old!["agent"]!);
                foreach (var (k, v) in WorldSave.Agent(w, a, Agent, shared)) inner[k] = v;
                record["agent"] = inner;
                Creature(w, a.Id, record, Agent);
            }
            else
                foreach (var (k, v) in WorldSave.Agent(w, a, Agent, shared)) record[k] = v;
        }

        var world = Header(w, Agent, shared);
        world["archive_version"] = template.World["archive_version"];
        world["map"] = Map(w);

        var manager = (Rec)template.World["agent_manager"]!;
        world["agent_manager"] = Fields(
            // the list from its front: the end of Agents, which updates first
            ("agents", Enumerable.Reverse(live).Select(a => (object?)new List<object?> { (int)Unid(a), refs[Unid(a)] }).ToList()),
            ("smell_categories", w.Smells.Categories.Select(c => (object?)c).ToList()),
            ("handles", ((List<object?>)Copy(manager["handles"])!).Where(h => h != null).ToList()),
            ("base_unique_id", (int)(w.NextId - 1)),
            ("deferred_scripts", Copy(manager["deferred_scripts"])));

        // the creature list: the loaded order, then those born since
        var handles = (List<object?>)((Rec)world["agent_manager"]!)["handles"]!;
        handles.AddRange(live.Where(a => a.Kind == Kind.Creature && !loaded.ContainsKey(a.Id)).Select(a => (object?)refs[a.Id]));

        var modules = (Rec)Copy(template.World["modules"])!;
        if (modules.TryGetValue("netbabel", out var net))
        {
            foreach (var key in new[] { "whose_wanted", "hearing" })
            {
                var channels = (Rec)((Rec)net!)[key]!;
                foreach (var channel in channels.Keys.ToList())
                    channels[channel] = ((List<object?>)channels[channel]!).Where(x => x != null).ToList();
            }
            var hearing = (Rec)((Rec)net!)["hearing"]!;
            foreach (var (channel, ids) in w.Net.Hearing)
            {
                var list = hearing.TryGetValue(channel, out var had) ? (List<object?>)had! : new();
                foreach (var id in ids)
                    if (Agent(id) is { } r && !list.OfType<Ref>().Any(x => x.Target == r.Target)) list.Add(r);
                hearing[channel] = list;
            }
        }
        world["modules"] = modules;
        return SaveFile.Of(template.Header, world);
    }

    internal static string Class(Anima.C2E.World.Agent a) => a.Kind == Kind.Hand ? "PointerAgent" : a.Kind == Kind.Creature ? "SkeletalCreature"
        : a.Caos == null ? throw new NotSupportedException($"WorldSave.World: agent {a.Id} has no CAOS side")
        : a.Vehicle != null ? "Vehicle" : a.Simple ? "SimpleAgent" : "CompoundAgent";
}
