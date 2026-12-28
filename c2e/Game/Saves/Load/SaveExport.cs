using System.Globalization;
using System.Text.Json.Nodes;
using Ref = Anima.C2E.Game.SaveFile.Ref;
using Rec = Anima.C2E.Game.SaveFile.Rec;
using Var = Anima.C2E.Game.SaveFile.Var;

namespace Anima.C2E.Game;

/// <summary>
/// The two documents <see cref="SaveImport"/> reads, built in memory from a <see cref="SaveFile"/>. The live state
/// and the whole map (no cut: the import removes a map's emitters). The fields are documented where they are written;
/// the saves are checked by the round trips and the golden run, not by a second exporter.
/// </summary>
public sealed class SaveExport
{
    static readonly string[] AgentClasses = ["SimpleAgent", "CompoundAgent", "Vehicle", "PointerAgent", "SkeletalCreature"];
    static readonly string[] Faculties = ["sensory", "brain", "motor", "linguistic", "reproductive", "expressive", "music",
        "life", "biochemistry"];    // Creature +d2c..+d4c in save order
    const float NotFloating = -9876f;

    readonly Rec _world;
    readonly List<Rec> _objects;
    readonly Dictionary<Rec, int> _unid = new(ReferenceEqualityComparer.Instance);    // agent object → UNID
    readonly SortedDictionary<string, int> _cant = new(StringComparer.Ordinal);
    int _badRefs;

    SaveExport(SaveFile save)
    {
        _world = save.World;
        _objects = save.Objects;
        foreach (var e in L(R(_world["agent_manager"])["agents"]))
            if (e != null && L(e)[1] is Ref { Target: { } t }) _unid[t] = I(L(e)[0]);
    }

    /// <summary>A CREA chunk's creature (object-archive root) as one agent document, as <see cref="StateDocument"/> gives
    /// for a world's creature; pointers to other agents come out as -1 (as in PRAY IMPO).</summary>
    public static JsonObject CreatureAgent(SaveFile crea, int unid)
    {
        var top = ((Ref)crea.Root!).Target!;
        var e = new SaveExport(crea, top, unid);
        return e.Agent(top);
    }

    SaveExport(SaveFile save, Rec top, int unid)
    {
        _world = null!;
        _objects = save.Objects;
        _unid[top] = unid;
    }

    // ----------------------------------------------------------- values

    static Rec R(object? v) => (Rec)v!;
    static List<object?> L(object? v) => (List<object?>)v!;
    static int I(object? v) => (int)v!;
    static float F(object? v) => (float)v!;
    static string S(object? v) => (string)v!;
    static Rec? Target(object? v) => (v as Ref)?.Target;
    static JsonArray Arr(IEnumerable<JsonNode?> items) => new(items.ToArray());
    static JsonArray Nums(params int[] v) => Arr(v.Select(x => (JsonNode?)JsonValue.Create(x)));
    static JsonNode Num(float f) => float.IsFinite(f)
        ? JsonValue.Create((double)f) : JsonValue.Create(f.ToString(CultureInfo.InvariantCulture));
    void Cant(string what) => _cant[what] = _cant.GetValueOrDefault(what) + 1;

    /// <summary>An agent pointer → its UNID; 0 for null, -1 for a pointer to something AgentManager doesn't list.</summary>
    int AgentRef(object? v)
    {
        if (v is not Ref { Target: { } t }) return 0;
        if (_unid.TryGetValue(t, out int u)) return u;
        _badRefs++;
        return -1;
    }

    JsonArray AgentRefs(object? list) => Arr(L(list).Select(x => (JsonNode?)JsonValue.Create(AgentRef(x))));

    JsonObject Value(object? v) => (v is Var x ? x.Read : v) switch
    {
        int i => new() { ["i"] = i },
        float f => new() { ["f"] = Num(f) },
        string s => new() { ["s"] = s },
        var r => new() { ["a"] = AgentRef(r) },
    };

    /// <summary>OV / VA variables that aren't numeric zero, by index.</summary>
    JsonObject Vars(object? list)
    {
        var o = new JsonObject();
        var l = L(list);
        for (int i = 0; i < l.Count; i++)
            if (((Var)l[i]!).Read is not 0) o[i.ToString(CultureInfo.InvariantCulture)] = Value(l[i]);
        return o;
    }

    /// <summary>A decoded value as JSON: agent pointers → {"a": unid}, other objects inlined (null for the classes in
    /// <paramref name="stop"/>), bytes → hex, _id/_at dropped.</summary>
    JsonNode? Clean(object? v, string? stop = null) => v switch
    {
        null => null,
        int i => JsonValue.Create(i),
        float f => Num(f),
        string s => JsonValue.Create(s),
        byte[] b => JsonValue.Create(Convert.ToHexString(b).ToLowerInvariant()),
        SaveFile.FixedText t => JsonValue.Create(t.Chars.TrimEnd('\0')),
        Var x => Clean(x.Read, stop),
        SaveFile.FloatPtr p => JsonValue.Create(p.Id),
        Ref { Target: { } t } => _unid.TryGetValue(t, out int u) ? new JsonObject { ["a"] = u }
            : S(t["_class"]) == stop ? null : Clean(t, stop),
        Ref r => Arr([JsonValue.Create(r.Special == -3 ? "raw" : "root")]),
        Rec r => Fields(r, ["_id", "_at"], stop),
        List<object?> l => Arr(l.Select(x => Clean(x, stop))),
        _ => throw new InvalidDataException(v.GetType().Name),
    };

    JsonObject Fields(Rec r, string[] skip, string? stop = null) =>
        new(r.Where(kv => !skip.Contains(kv.Key)).Select(kv => KeyValuePair.Create(kv.Key, Clean(kv.Value, stop))));

    // ----------------------------------------------------------- parts

    void Image(Rec e, JsonObject d)
    {
        int first = I(e["absolute_base"]), n = Math.Clamp(I(e["anim_length"]), 0, 100);
        d["sprite"] = S(R(e["sprite"])["name"]);
        d["first"] = first;
        d["count"] = I(e["image_count"]);
        d["base"] = I(e["pose_base"]) - first;
        d["image"] = I(e["current_image"]) - first;
        d["plane"] = I(e["plane"]);
        d["anim"] = Arr(L(e["anim"]).Take(n).Select(x => Clean(x)));
        d["anim_index"] = I(e["anim_pos"]);
        d["frame_rate"] = I(e["frame_rate"]);
        d["frame_counter"] = I(e["frame_counter"]);
        d["w"] = I(e["width"]);
        d["h"] = I(e["height"]);
        var raw = new JsonObject();
        if (I(e["base_image"]) != first) raw["base_image"] = I(e["base_image"]);
        var overlay = S(R(e["overlay_sprite"])["name"]);
        if (overlay.Length > 0) raw["overlay"] = Arr([JsonValue.Create(overlay), JsonValue.Create(I(e["overlay_index"]))]);
        if (I(e["camera_shy"]) != 0) raw["camera_shy"] = I(e["camera_shy"]);
        if (I(e["alpha_on"]) != 0) raw["alpha"] = I(e["alpha"]);
        if (I(e["linked"]) == 0) raw["hidden"] = 1;
        if (raw.Count > 0) d["raw"] = raw;
    }

    JsonObject Part(int n, Rec p)
    {
        string cls = S(p["_class"]);
        var e = Target(p["entity"])!;
        var d = new JsonObject { ["n"] = n, ["cls"] = cls, ["rel"] = Clean(p["rel_pos"]), ["rel_plane"] = I(p["rel_plane"]) };
        Image(e, d);
        if (I(p["pixel_perfect"]) == 0)
        {
            var raw = d["raw"] as JsonObject;
            if (raw == null) d["raw"] = raw = new JsonObject();
            raw["pixel_perfect"] = 0;
        }
        switch (cls)
        {
            case "UIButton":
                d["button"] = new JsonObject
                {
                    ["message"] = I(p["message"]), ["pixel"] = I(p["pixel_hit"]) != 0,
                    ["anim"] = Clean(p["anim"]), ["hover_anim"] = Clean(p["hover_anim"]),
                };
                break;
            case "UIText" or "UIFixedText":
                var text = new JsonObject
                {
                    ["text"] = S(p["text"]), ["font"] = S(p["font"]), ["attributes"] = Clean(p["attributes"]),
                    ["page"] = I(p["current_page"]), ["raw_text"] = S(p["raw_text"]), ["lines"] = Clean(p["lines"]),
                    ["pages"] = Clean(p["pages"]),
                };
                if (cls == "UIText")
                {
                    text["message"] = I(p["message"]);
                    text["focus"] = I(p["focus"]);
                    text["cursor"] = I(p["cursor_pos"]);
                    Cant("text part (" + cls + ")");
                }
                d["text"] = text;
                break;
            case "CameraPart":
                var rc = Target(Target(p["camera"])!["camera"])!;
                var cam = Camera(rc);
                cam["surface"] = Nums(I(rc["surface_width"]), I(rc["surface_height"]));
                cam["scale"] = Arr([Num(F(rc["scale_x"])), Num(F(rc["scale_y"]))]);
                cam["id"] = I(rc["_id"]);
                cam["sprite_rect"] = Clean(rc["sprite_rect"]);
                d["camera"] = cam;
                if (I(rc["plane"]) != I(e["plane"])) Cant("camera sprite plane != image plane");
                Cant("camera part (rendering)");
                break;
            case "CompoundPart": break;
            default: Cant("part class " + cls); break;
        }
        return d;
    }

    internal const string KeptCamera = "interest_level unused_1c unused_20 middle_dragging drag_x drag_y " +
        "scroll_speed_x scroll_speed_y scroll_index_x scroll_index_y scroll_dir_x scroll_dir_y metaroom_change_pending " +
        "disabled view1 view2 background background2";

    JsonObject Camera(Rec c) => new()
    {
        ["view_area"] = Clean(c["view_area"]),
        ["view_position"] = Clean(c["view_position"]),
        ["display"] = Nums(I(c["display_width"]), I(c["display_height"])),
        ["pan"] = Arr(L(c["pan_step"]).Concat(L(c["pan_remaining"])).Concat(L(c["pan_moved"])).Select(x => Clean(x))),
        ["track"] = AgentRef(c["track"]),
        ["track_args"] = Arr(new[] { c["track_x_percent"], c["track_y_percent"], c["track_style"], c["track_transition"] }
            .Concat(L(c["track_check_view"])).Append(c["track_metaroom"]).Append(c["track_in_rect"]).Select(x => Clean(x))),
    };

    // ----------------------------------------------------------- VMs and agents

    JsonObject Vm(Rec m)
    {
        var s = Target(m["script"]);
        return new JsonObject
        {
            ["state"] = I(m["state"]), ["ip"] = I(m["ip"]), ["instr"] = I(m["instr"]),
            ["script"] = s == null ? null : Clean(s["classifier"]),
            ["targ"] = AgentRef(m["targ"]), ["ownr"] = AgentRef(m["ownr"]), ["from_"] = Value(m["from"]),
            ["it"] = AgentRef(m["it"]), ["p1"] = Value(m["p1"]), ["p2"] = Value(m["p2"]),
            ["stack"] = Clean(m["stack"]), ["enum"] = AgentRefs(m["enum_agents"]), ["strings"] = Clean(m["strings"]),
            ["va"] = Vars(m["va"]),
            ["blocked_on"] = S(m["blocked_on"]),
            ["raw"] = new JsonObject { ["flag_5c"] = I(m["flag_5c"]), ["x84"] = I(m["x84"]) },
            ["camera"] = Target(m["obj_60"]) is { } c ? I(c["_id"]) : 0,
        };
    }

    /// <summary>Per agent with ports (by UNID): its inputs [name, description, x, y, message, countdown] and outputs
    /// [name, description, x, y, [[listener UNID, input index]...] in connection order], null for an unused index. The
    /// state document ("cant_hold") only counts them.</summary>
    JsonObject Ports()
    {
        var inputs = new Dictionary<Rec, (int Unid, int Index)>(ReferenceEqualityComparer.Instance);
        var holders = new List<(int Unid, Rec Top, List<Rec?> In, List<Rec?> Out)>();
        foreach (var (top, unid) in _unid)
        {
            var a = top.ContainsKey("classifier") ? top : R(top["agent"]);
            var pin = L(a["ports_in"]).Select(Target).ToList();
            var pout = L(a["ports_out"]).Select(Target).ToList();
            if (pin.Count + pout.Count == 0) continue;
            holders.Add((unid, top, pin, pout));
            for (int i = 0; i < pin.Count; i++)
                if (pin[i] is { } p) inputs[p] = (unid, i);
        }
        var result = new JsonObject();
        int connected = 0, listened = 0;
        JsonArray Port(Rec p, Rec holder, params JsonNode?[] more)
        {
            if (!ReferenceEquals(Target(p["owner"]), holder)) Cant("port owned by another agent");
            var at = L(p["rel_pos"]);
            return Arr(new JsonNode?[] { S(p["name"]), S(p["description"]), Num(F(at[0])), Num(F(at[1])) }.Concat(more));
        }
        foreach (var (unid, top, pin, pout) in holders.OrderBy(h => h.Unid))
        {
            var ins = pin.Select(p =>
            {
                if (p == null) return null;
                if (Target(p["connected_to"]) != null) connected++;
                return (JsonNode?)Port(p, top, I(p["message"]), I(p["glow"]));
            });
            var outs = pout.Select(p => p == null ? null : (JsonNode?)Port(p, top, Arr(L(p["connections"]).Select(c =>
            {
                if (Target(c) is not { } l || !inputs.TryGetValue(l, out var at) || !ReferenceEquals(Target(l["connected_to"]), p))
                    { Cant("port connection"); return null; }
                listened++;
                return (JsonNode?)Nums(at.Unid, at.Index);
            }))));
            result[unid.ToString(CultureInfo.InvariantCulture)] = new JsonObject { ["in"] = Arr(ins), ["out"] = Arr(outs) };
        }
        if (connected != listened) Cant("port connection");
        return result;
    }

    JsonObject Agent(Rec top)
    {
        string cls = S(top["_class"]);
        var a = top.ContainsKey("classifier") ? top : R(top["agent"]);
        var classifier = L(a["classifier"]);
        var ca = L(a["c2c_c3c"]);
        var pos = L(a["position"]);
        var fp = L(a["float_pos"]);
        int cato = I(L(a["c83_c6c"])[1]);
        var names = new JsonObject();
        foreach (var pair in L(a["name_vars"]))
        {
            var key = ((Var)L(pair)[0]!).Value switch    // CaosHost.NameKey's form
            {
                string k => k,
                int i => "\u0001" + i.ToString(CultureInfo.InvariantCulture),
                float f => "\u0002" + f.ToString("R", CultureInfo.InvariantCulture),
                _ => throw new InvalidDataException("NAME key is an agent"),
            };
            names[key] = Value(L(pair)[1]);
        }
        var d = new JsonObject
        {
            ["unid"] = _unid.TryGetValue(top, out int u) ? JsonValue.Create(u) : null,
            ["cls"] = cls, ["c"] = Arr(classifier.Take(3).Select(x => Clean(x))),
            ["attr"] = I(a["attr"]), ["bhvr"] = I(a["bhvr"]),
            ["x"] = Clean(pos[0]), ["y"] = Clean(pos[1]), ["w"] = Clean(a["width"]), ["h"] = Clean(a["height"]),
            ["floating"] = F(fp[0]) == NotFloating ? null : Clean(fp),
            ["float_with"] = AgentRef(a["handle_bdc"]),
            ["elas"] = I(a["elas"]), ["fric"] = I(a["fric"]), ["aero"] = I(a["aero"]), ["perm"] = I(a["perm"]),
            ["accg"] = Clean(a["accg"]),
            ["ca"] = I(ca[0]), ["ca_rate"] = Num(BitConverter.Int32BitsToSingle(I(ca[1]))),
            ["emit_ca"] = I(ca[3]), ["emit_rate"] = Num(BitConverter.Int32BitsToSingle(I(ca[4]))), ["emit_room"] = I(ca[6]),
            ["timer_period"] = I(a["tick"]), ["timer_count"] = I(a["b5c"]), ["dying"] = I(a["b7d"]), ["imsk"] = I(a["imsk"]),
            ["clac"] = I(a["clac?_c1c"]), ["rnge"] = Clean(a["rnge"]),
            ["cato"] = cato,
            ["puhl"] = Clean(a["vec_b24"]), ["pupt"] = Clean(a["vec_b34"]),
            ["ov"] = Vars(a["ov"]),
            ["names"] = names,
            ["genomes"] = Clean(a["genomes"]),
        };
        var parts = new List<JsonObject>();
        if (cls is "SimpleAgent" or "PointerAgent" && Target(a["b44_obj"]) is { } image)
        {
            var p0 = new JsonObject
            {
                ["n"] = 0, ["cls"] = "SimpleAgent", ["rel"] = Arr([Num(0), Num(0)]), ["rel_plane"] = 0,
            };
            Image(image, p0);
            parts.Add(p0);
        }
        if (a.GetValueOrDefault("parts") is List<object?> list)
            for (int n = 0; n < list.Count; n++)
                if (Target(list[n]) is { } p) parts.Add(Part(n, p));
        d["plane"] = parts.Count > 0 ? parts[0]["plane"]!.DeepClone() : null;
        d["parts"] = Arr(parts);
        d["normal_plane"] = a.TryGetValue("simple", out var simple) ? Clean(L(simple)[0])
            : a.TryGetValue("cc8", out var cc8) ? Clean(cc8) : null;
        if (a.TryGetValue("vehicle", out var vehicle))
        {
            var v = R(vehicle);
            d["cabin"] = new JsonObject
            {
                ["box"] = Clean(v["cabin"]), ["plane"] = I(v["ce0"]), ["capacity"] = I(v["ce4"]), ["cabv"] = I(v["ce8"]),
                ["passengers"] = AgentRefs(v["passengers"]),
            };
        }
        d["vms"] = Arr(L(a["rooms_ac8"]).Select(Target).OfType<Rec>().Select(Vm));
        d["carrier?_b78"] = AgentRef(a["handle_b78"]);
        d["carried?_b74"] = AgentRef(a["handle_b74"]);
        var raw = new JsonObject();
        foreach (var k in "a90 b6c b7c c4c x18 vec_bb8 bf8 bfc c00 c10 c14 c48 c54 clac?_c18 c20 c88 c80_c5c c83_c6c vec_bc4 box_c70 bc0".Split(' '))
            raw[k] = Clean(a[k]);
        var ports = new[] { L(a["ports_in"]).Count, L(a["ports_out"]).Count };
        raw["presence"] = PresenceHex(R(a["presence"]));
        raw["live_a8c"] = I(a["paused"]);
        raw["c34"] = I(ca[2]);
        raw["c44"] = I(ca[5]);
        raw["ports"] = Nums(ports);
        raw["handles_be0"] = AgentRefs(a["handles_be0"]);
        if (cls == "PointerAgent")
        {
            var p = R(a["pointer"]);
            raw["pointer"] = new JsonObject(new[] { "hotspot", "name", "u16_ce6", "ce4", "u8_cc9" }
                .Select(k => KeyValuePair.Create(k, Clean(p[k]))));
        }
        if (cls == "SkeletalCreature") d["creature"] = Creature(top);
        d["raw"] = raw;
        return d;
    }

    static JsonArray Bits(object? floats) => Arr(L(floats).Select(x => (JsonNode?)JsonValue.Create(BitConverter.SingleToInt32Bits(F(x)))));

    /// <summary>The Agent::Write fields the world doesn't simulate, for <see cref="WorldSave.Agent"/> (ints and strings only).</summary>
    JsonObject KeptAgent(Rec top)
    {
        var a = top.ContainsKey("classifier") ? top : R(top["agent"]);
        var c80 = L(a["c80_c5c"]);
        var c83 = L(a["c83_c6c"]);
        var ca = L(a["c2c_c3c"]);
        var d = new JsonObject();
        foreach (var k in "version b7c clac?_c1c bc0 trailer x18 c20 c88 voice genomes".Split(' ')) d[k] = Clean(a[k]);
        d["event"] = Clean(L(a["classifier"])[3]);
        d["c80"] = Arr(c80.Take(5).Select(x => Clean(x)));
        d["c83"] = Clean(c83[0]);
        d["cato"] = Clean(c83[1]);
        d["box_c70"] = Arr(L(a["box_c70"]).Select(x => (JsonNode?)JsonValue.Create(BitConverter.SingleToInt32Bits(F(x)))));
        d["c34"] = Clean(ca[2]);
        d["c3c"] = Clean(ca[6]);
        d["handles_be0"] = AgentRefs(a["handles_be0"]);
        // the loaded position and size (float bits), to tell whether the core box below still holds
        d["c10"] = Clean(a["c10"]);
        d["pos"] = Bits(a["position"]);
        d["size"] = Bits(new List<object?> { a["width"], a["height"] });
        d["c68"] = Arr(c83.Skip(2).Select(x => Clean(x)));
        d["bc4"] = Bits(a["vec_bc4"]);
        // the hand keeps its own model: DS's pointer fields as they were
        if (S(top["_class"]) == "PointerAgent")
        {
            var hand = new JsonObject();
            foreach (var k in "a90 attr bhvr elas fric bf8 bfc c00 aero perm".Split(' ')) hand[k] = Clean(a[k]);
            d["hand"] = hand;
            d["hand_floats"] = Bits(new List<object?> { a["accg"], a["width"], a["height"] });
            d["hand_last"] = Arr(c80.Skip(5).Select(x => Clean(x)));
            d["hand_presence"] = PresenceHex(R(a["presence"]));
        }
        // what the part records hold that the world doesn't simulate (SaveRecords.Pack)
        var self = new[] { "agent", "track", "keep_up_with" };
        if (Target(a.GetValueOrDefault("b44_obj")) is { } image) d["image"] = SaveRecords.Pack(image, self);
        if (top.TryGetValue("simple", out var simple)) d["simple1"] = Clean(L(simple)[1]);
        if (top.GetValueOrDefault("parts") is List<object?> list)
        {
            var parts = new JsonObject();
            for (int n = 0; n < list.Count; n++)
                if (Target(list[n]) is { } p) parts[n.ToString(CultureInfo.InvariantCulture)] = SaveRecords.Pack(p, self);
            d["parts"] = parts;
            d["nparts"] = list.Count;
        }
        if (top.TryGetValue("pointer", out var pointer))
        {
            var p = new SaveFile.Rec();
            foreach (var (k, v) in R(pointer)) p[k] = v;
            int Unid(object? v) => Target(v) is { } t && _unid.TryGetValue(t, out int u) ? u : 0;
            p["objs"] = L(p["objs"]).Select(x => (object?)Unid(x)).ToList();
            p["h1"] = Unid(p["h1"]);
            p["h2"] = Unid(p["h2"]);
            d["pointer"] = SaveRecords.Pack(p);
        }
        d["points_b24"] = L(a["vec_b24"]).Count;
        d["points_b34"] = L(a["vec_b34"]).Count;
        return d;
    }

    /// <summary>The presence block's saved bytes, from its fields in order (all ints and floats).</summary>
    static string PresenceHex(Rec presence)
    {
        var bytes = new List<byte>();
        void Add(object? v)
        {
            if (v is List<object?> l) foreach (var x in l) Add(x);
            else bytes.AddRange(v is float f ? BitConverter.GetBytes(f) : BitConverter.GetBytes(I(v)));
        }
        foreach (var v in presence.Values) Add(v);
        return Convert.ToHexString(bytes.ToArray()).ToLowerInvariant();
    }

    // ----------------------------------------------------------- creatures

    JsonObject Brain(Rec b)
    {
        var lobes = L(b["lobes"]).Select(x => Target(x)!).ToList();
        var tracts = L(b["tracts"]).Select(x => Target(x)!).ToList();
        var o = Fields(b, ["_id", "_at", "lobes", "tracts", "components", "instincts"]);
        o["lobes"] = Arr(lobes.Select(x => Clean(x)));
        o["tracts"] = Arr(tracts.Select(t =>
        {
            var j = Fields(t, ["_id", "_at", "src", "dst"]);
            j["src"] = lobes.IndexOf(Target(t["src"])!);    // lobe indices
            j["dst"] = lobes.IndexOf(Target(t["dst"])!);
            return j;
        }));
        o["components"] = Arr(L(b["components"]).Select(x =>
        {
            int i = lobes.IndexOf(Target(x)!);
            return Arr([JsonValue.Create(i >= 0 ? "lobe" : "tract"), JsonValue.Create(i >= 0 ? i : tracts.IndexOf(Target(x)!))]);
        }));
        o["instincts"] = Arr(L(b["instincts"]).Select(x => Clean(Target(x), "Brain")));
        return o;
    }

    JsonObject Creature(Rec top)
    {
        var cr = R(top["creature"]);
        var skeletal = Fields(top, ["_id", "_at", "_class", "agent", "creature", "body", "body_parts", "limbs"]);
        if (Target(top["body"]) is { } body) skeletal["pregnancy_stage"] = I(body["pregnancy_stage"]);
        if (Target(L(top["limbs"])[0]) is { } head)
        {
            var h = new JsonObject
            {
                ["image"] = I(head["current_image"]), ["view"] = I(head["pose"]), ["mirror"] = I(head["mirror"]),
                ["image_count"] = I(head["head_image_count"]),
            };
            if (I(head["hair"]) != 0) h["hair"] = I(head["hair"]);
            skeletal["head"] = h;
        }
        // worn clothing as [part, layer, item]; only when dressed, so the document is unchanged otherwise
        var clothes = new JsonArray();
        foreach (var p in SaveFile.BodyParts(top))
        {
            if (Target(p["overlay"]) is not { } o) continue;
            var layers = L(o["layers"]);
            for (int l = 0; l < 4; l++)
            {
                int item = I(layers[l] is List<object?> pair ? pair[0] : layers[l]);
                if (item != -1) clothes.Add((JsonNode)Arr([JsonValue.Create(I(p["part"])), JsonValue.Create(l), JsonValue.Create(item)]));
            }
        }
        if (clothes.Count > 0) skeletal["clothes"] = clothes;
        skeletal["views"] = Arr([.. SaveFile.BodyParts(top).Where(p => I(p["part"]) is >= 1 and < 14).Select(p =>
            (JsonNode)Arr([JsonValue.Create(I(p["part"])), JsonValue.Create(I(p["pose"])),
                           JsonValue.Create(I(p["current_image"]) - I(p["base_image"]))]))]);
        var faculties = new JsonObject();
        var refs = L(cr["faculties"]);
        for (int i = 0; i < Faculties.Length; i++)
        {
            var o = Target(refs[i]);
            faculties[Faculties[i]] = o == null ? null
                : Faculties[i] == "brain" ? Brain(o)
                : Clean(o, "Biochemistry");     // organs point back at their biochemistry
        }
        Cant("creature body parts (host side)");
        return new JsonObject { ["skeletal"] = skeletal, ["own"] = Fields(cr, ["faculties"]), ["faculties"] = faculties };
    }

    // ----------------------------------------------------------- the two documents

    JsonObject Message(Rec m) => new()
    {
        ["to"] = AgentRef(m["to"]), ["from_"] = Value(m["from_"]), ["message"] = I(m["message"]),
        ["p1"] = Value(m["p1"]), ["p2"] = Value(m["p2"]), ["time"] = I(m["time"]),
    };

    /// <summary>The live-state document. <paramref name="path"/> is the save file (its folder holds Genetics and the
    /// bootstrap choices); <paramref name="worldName"/> defaults to that folder's name.</summary>
    public static JsonObject State(SaveFile save, string path, string? worldName = null) =>
        new SaveExport(save).StateDocument(path, worldName);

    JsonObject StateDocument(string path, string? worldName)
    {
        var w = _world;
        var scripts = new JsonArray();
        foreach (var x in L(R(w["scriptorium"])["scripts"]))
        {
            if (Target(x) is not { } ms) { Cant("null scriptorium slot"); continue; }
            scripts.Add((JsonNode)new JsonObject
            {
                ["c"] = Clean(ms["classifier"]), ["code"] = Clean(ms["code"]),
                ["source"] = Target(ms["debug"]) is { } dbg ? S(dbg["source"]) : null,
            });
        }
        var maps = new JsonArray();
        foreach (var x in L(R(w["scriptorium"])["scripts"]))
            if (Target(x) is { } ms)
                maps.Add((JsonNode?)(Target(ms["debug"]) is { } dbg ? Clean(dbg["address_to_source"]) : new JsonArray()));
        var agents = Arr(_objects.Where(o => AgentClasses.Contains(S(o["_class"])))
            .OrderBy(o => _unid.GetValueOrDefault(o, -1)).ToList().Select(Agent));
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        string genetics = Path.Combine(folder, "Genetics");
        var world = new JsonObject
        {
            ["name"] = worldName ?? Path.GetFileName(folder), ["name_field"] = S(w["name"]), ["uid"] = S(w["world_uid"]),
            ["tick"] = I(w["world_tick"]), ["paused"] = I(w["paused"]), ["seasons"] = I(w["seasons"]),
            ["days_per_season"] = I(w["days_per_season"]), ["day_minutes"] = I(w["day_minutes"]),
            ["days_per_year"] = I(w["days_per_year"]), ["selected_creature"] = AgentRef(w["selected_creature"]),
            ["installed_folders"] = Clean(w["installed_folders"]),
            ["no_aux_bootstrap"] = Arr(new[] { 0, 1 }.Select(n =>
            {
                string f = Path.Combine(folder, $"engine_no_auxiliary_bootstrap_{n}");
                return File.Exists(f) ? (JsonNode?)JsonValue.Create(int.Parse(File.ReadAllText(f).Trim(), CultureInfo.InvariantCulture)) : null;
            })),
        };
        var messages = R(w["messages"]);
        var outDoc = new JsonObject
        {
            ["format"] = "ds-save-export", ["version"] = 1, ["source"] = path,
            ["genetics"] = Directory.Exists(genetics) ? genetics : null,
            ["world"] = world,
            ["game_vars"] = new JsonObject(R(w["game_vars"]).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)Value(kv.Value)))),
            ["messages"] = new JsonObject(new[] { "delayed", "immediate" }.Select(q =>
                KeyValuePair.Create(q, (JsonNode?)Arr(L(messages[q]).Select(m => Message(R(m))))))),
            ["scriptorium"] = scripts,
            ["agents"] = agents,
            ["histories"] = new JsonObject(R(w["histories"]).Select(kv =>
            {
                var h = R(kv.Value);
                return KeyValuePair.Create(kv.Key, (JsonNode?)new JsonObject
                {
                    ["gend"] = I(h["gender"]), ["gnus"] = I(h["genus"]), ["mute"] = I(h["mutations"]),
                    ["cros"] = I(h["crossovers"]), ["name"] = S(h["name"]), ["vari"] = I(h["variant"]),
                    ["wvet"] = I(h["warp_veteran"]), ["x44"] = I(h["x44"]), ["s34"] = S(h["s34"]),
                    ["events"] = Arr(L(h["events"]).Select(R).Select(e => Arr(
                        "type mon1 mon2 age_ticks world_tick real_time stage user_text photo world_name world_uid network_user x84 s88"
                            .Split(' ').Select(k => Clean(e[k]))))),
                });
            })),
        };
        var cam = R(w["main_camera"]);
        var main = Camera(cam);
        main["metaroom"] = I(R(w["map"])["x3ea4"]);
        main["remote"] = Arr(L(cam["remote_cameras"]).Select(Target).OfType<Rec>().Select(c => (JsonNode?)JsonValue.Create(I(c["_id"]))));
        outDoc["main_camera"] = main;
        outDoc["porch_files"] = Arr(L(w["strings"]).Select(s => (JsonNode?)JsonValue.Create(s?.ToString() ?? "")));
        foreach (var k in new[] { "tints", "modules", "file_lists" })
            if (w[k] is System.Collections.ICollection { Count: > 0 }) Cant("world " + k);
        var manager = R(w["agent_manager"]);
        outDoc["base_unique_id"] = I(manager["base_unique_id"]);
        outDoc["smell_categories"] = Clean(manager["smell_categories"]);
        outDoc["list_order"] = Arr(L(manager["agents"]).OfType<List<object?>>().Where(e => I(e[0]) >= 0)
            .Select(e => Clean(e[0])));
        // not simulated, so not in the state document: what SaveBuild writes back and the world doesn't simulate
        var camera = new JsonObject();
        foreach (var k in KeptCamera.Split(' ')) camera[k] = Clean(cam[k]);
        camera["keeps_pointer"] = Target(cam["keep_up_with"]) != null ? 1 : 0;
        outDoc["ds"] = new JsonObject
        {
            ["script_maps"] = maps,
            ["ports"] = Ports(),
            ["agents"] = new JsonObject(L(manager["agents"]).OfType<List<object?>>().Where(e => e[1] != null)
                .Select(e => KeyValuePair.Create(I(e[0]).ToString(CultureInfo.InvariantCulture), (JsonNode?)KeptAgent(Target(e[1])!)))),
            ["header"] = new JsonObject
            {
                ["name"] = S(w["name"]), ["zero"] = I(w["zero"]), ["x7b5c"] = I(w["x7b5c"]), ["tints"] = Clean(w["tints"]),
                ["file_lists"] = Clean(w["file_lists"]), ["strings"] = Clean(w["strings"]), ["camera"] = camera,
            },
        };
        outDoc["cant_hold"] = new JsonObject(_cant.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(kv.Value))));
        outDoc["bad_refs"] = _badRefs;
        return outDoc;
    }

    /// <summary>The whole map of a save, as a <see cref="MapBuilder"/> taken as saved plus the CA state (<see cref="SavedMap"/>).</summary>
    public static SavedMap Map(SaveFile save, string path)
    {
        var x = new SaveExport(save);
        return x.MapDocument();
    }

    static float[] Pair(object? v) => L(v).Select(F).ToArray();

    SavedMap MapDocument()
    {
        var m = R(_world["map"]);
        List<Rec> Of(string cls) => _objects.Where(o => S(o["_class"]) == cls).ToList();
        var roomList = Of("Room");
        var keep = roomList.Select(r => I(r["id"])).ToHashSet();
        int Kept(object? id) => keep.Contains(I(id)) ? I(id) : -1;
        float Bits(string k) => BitConverter.Int32BitsToSingle(I(m[k]));
        var mb = new MapBuilder(Bits("x4208"), Bits("x420c"), Bits("x4210"));

        // doors and links in the map's own list order, the order UpdateCurrentCAProperty mixes them in
        var walls = new List<float[]>();   // each door's saved +44/+48 as they are: garbage on a one-room door
        var doorOf = new Dictionary<Rec, Door>(ReferenceEqualityComparer.Instance);
        var dropped = new Dictionary<int, float>();
        foreach (var d in L(m["doors"]).Select(o => Target(o)!))
        {
            var ids = L(d["rooms"]).Select(I).ToList();
            var ins = ids.Where(keep.Contains).ToList();
            if (ins.Count == 0) continue;
            bool both = ins.Count == 2, cut = I(d["n_rooms"]) == 2 && !both;
            if (cut) dropped[ins[0]] = dropped.GetValueOrDefault(ins[0]) + F(d[ins[0] == ids[0] ? "x44" : "x48"]);
            walls.Add([F(d["x44"]), F(d["x48"])]);
            float[] s = Pair(d["start"]), e = Pair(d["end"]), v = Pair(d["vec"]);
            var line = L(d["line"]);
            float[] lo = Pair(line[0]), hi = Pair(line[1]);
            int a = Kept(ids[0]), b = Kept(ids[1]);
            var door = new Door(I(d["horizontal"]), both ? I(d["permeability"]) : 0, a >= 0 && b >= 0 ? 2 : 1,
                a, b, s[0], s[1], e[0], e[1])
            {
                Dx = v[0], Dy = v[1], BoxX0 = lo[0], BoxY0 = lo[1], BoxX1 = hi[0], BoxY1 = hi[1],
                WA = both ? F(d["x44"]) : 0, WB = both ? F(d["x48"]) : 0, Length = F(d["length"]),
            };
            doorOf[d] = door;
            mb.AllDoors.Add(door);
        }
        var linkOrder = L(m["list_41d8"]).Select(o => Target(o)!).ToList();
        if (linkOrder.Count != Of("Link").Count)
            throw new InvalidDataException($"Map +41d8 is not the link list: {linkOrder.Count} refs, {Of("Link").Count} links");
        foreach (var k in linkOrder)
        {
            var ids = L(k["rooms"]).Select(I).ToList();
            if (keep.Contains(ids[0]) && keep.Contains(ids[1]))
                mb.Links.Add(new Link { RoomA = ids[0], RoomB = ids[1], Perm = I(k["strength"]), Length = F(k["distance"]),
                                                   WA = F(k["x10"]), WB = F(k["x14"]) });
            else if (keep.Contains(ids[0]) || keep.Contains(ids[1]))
            {
                int r = keep.Contains(ids[0]) ? ids[0] : ids[1];
                dropped[r] = dropped.GetValueOrDefault(r) + F(k[r == ids[0] ? "x10" : "x14"]);
            }
        }
        Door? DoorAt(object? o) => Target(o) is { } d && doorOf.TryGetValue(d, out var door) ? door : null;
        IEnumerable<Door> Doors(object? list) => L(list).Select(o => doorOf[Target(o)!]);
        IEnumerable<int> Ids(object? list) => L(list).Where(i => keep.Contains(I(i))).Select(I);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        var roomCa = new Dictionary<int, (float[], float[], float[], float)>();
        var savedRooms = new Dictionary<int, MapSaveRoom>();
        foreach (var r in roomList)
        {
            int id = I(r["id"]);
            var ca = L(r["ca"]).Select(L).ToList();
            var x1c4 = L(r["x1c4"]);
            var doorLists = R(r["doors"]);
            var sides = R(r["neighbours"]);
            var near = L(r["x1e4"]);
            foreach (var p in new[] { L(r["bbox_top_left"]), L(r["bbox_bottom_right"]) })
            {
                minX = Math.Min(minX, F(p[0])); maxX = Math.Max(maxX, F(p[0]));
                minY = Math.Min(minY, F(p[1])); maxY = Math.Max(maxY, F(p[1]));
            }
            float[] fl = Pair(r["floor_left"]), fr = Pair(r["floor_right"]), cl = Pair(r["ceiling_left"]), cr = Pair(r["ceiling_right"]);
            float[] lo = Pair(r["bbox_top_left"]), hi = Pair(r["bbox_bottom_right"]), c = Pair(r["centre"]);
            var room = new Room
            {
                MapId = id, Metaroom = I(r["metaroom"]), Type = I(r["type"]),
                Xl = fl[0], Xr = fr[0], Ybl = fl[1], Ybr = fr[1], Ytl = cl[1], Ytr = cr[1],
                BoxX0 = lo[0], BoxY0 = lo[1], BoxX1 = hi[0], BoxY1 = hi[1], Cx = c[0], Cy = c[1],
                Perimeter = F(x1c4[3]), WSum = F(x1c4[2]) - dropped.GetValueOrDefault(id),
                LeftN = Kept(near[0]), RightN = Kept(near[1]), LDoor = DoorAt(r["obj_1ec"]), RDoor = DoorAt(r["obj_1f0"]),
            };
            room.Doors.AddRange(Doors(doorLists["all"]));
            room.Floor.AddRange(Doors(doorLists["floor"])); room.Ceiling.AddRange(Doors(doorLists["ceiling"]));
            room.Left.AddRange(Doors(doorLists["left"])); room.Right.AddRange(Doors(doorLists["right"]));
            room.MinPerm = room.Doors.Count == 0 ? 100 : room.Doors.Min(d => d.Perm);
            room.Nb.AddRange(Ids(sides["all"]));
            string[] sideNames = ["left", "right", "up", "down"];
            for (int k = 0; k < 4; k++) room.Side[k].AddRange(Ids(sides[sideNames[k]]));
            mb.Rooms.Add(id, room);
            roomCa[id] = (ca.Select(v => F(v[0])).ToArray(), ca.Select(v => F(v[1])).ToArray(), ca.Select(v => F(v[2])).ToArray(), F(x1c4[1]));
            savedRooms[id] = new MapSaveRoom(S(r["music"]), I(r["xcc"])) { CaNew = F(x1c4[0]) };
        }
        var metarooms = Of("MetaRoom");
        // what only a save keeps, for SaveBuild to write it back
        var kept = new MapSaveKept
        {
            X4 = I(m["x4"]), X3e9c = I(m["x3e9c"]), LastRoom = I(m["last_room"]),
            LastMetaroom = I(m["last_metaroom"]), V4214 = Pair(m["v4214"]), FreeIds = L(m["free_room_ids?"]).Select(I).ToArray(),
            Walls = walls.ToArray(), Rooms = savedRooms,
            Metarooms = metarooms.ToDictionary(r => I(r["id"]), r => new MapSaveMeta(I(r["x20"]), I(r["x24"]), S(r["music"]),
                L(r["backgrounds"]).Select(S).ToArray(), L(r["rooms"]).Select(I).ToArray())),
        };
        mb.Kept = kept;
        (mb.HighWater, mb.MetaHigh) = (kept.LastRoom, kept.LastMetaroom);
        (mb.MaxRight, mb.MaxBottom) = (kept.V4214[0], kept.V4214[1]);
        mb.RoomOrder.AddRange(kept.FreeIds);
        (mb.Gw, mb.Gh) = (I(m["grid_w"]), I(m["grid_h"]));
        mb.Grid = L(m["grid"]).Select(g => Ids(g).ToList()).ToArray();
        foreach (var r in L(m["int_41c8"]).SelectMany(i => metarooms.Where(r => I(r["id"]) == I(i))))
        {
            int id = I(r["id"]);
            float[] lo = Pair(r["top_left"]), hi = Pair(r["bottom_right"]);
            mb.AddSavedMetaRoom(id, new MapBuilder.MetaInfo(lo[0], lo[1], hi[0] - lo[0] + 1, hi[1] - lo[1] + 1, S(r["background"]) ?? ""),
                kept.Metarooms[id].Rooms.Where(mb.Rooms.ContainsKey).ToList());
        }
        return new SavedMap
        {
            Builder = mb, RoomCa = roomCa,
            CaRates = L(m["ca_rates"]).Select(t => L(t).Select(Pair).ToArray()).ToArray(),
            CaPhase = I(m["x5b24"]), WorldTick = I(_world["world_tick"]),
            Bounds = [minX, minY, maxX, maxY],
        };
    }
}
