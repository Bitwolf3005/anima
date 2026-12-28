using Anima.C2E.Caos;
using Anima.C2E.Life.Biochemistry;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Faculties;
using Rec = Anima.C2E.Game.SaveFile.Rec;
using Ref = Anima.C2E.Game.SaveFile.Ref;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>Small helpers shared by the save builders: new records, value lists, the kept-field packing.</summary>
public static class SaveRecords
{
    internal static List<object?> Slots(int n) => Enumerable.Repeat<object?>(null, n).ToList();

    internal static Rec Fields(params (string Key, object? Value)[] fields)
    {
        var r = new Rec();
        foreach (var (k, v) in fields) r[k] = v;
        return r;
    }

    internal static Ref New(string cls, params (string Key, object? Value)[] fields)
    {
        var r = Fields(fields);
        r["_class"] = cls;
        return new Ref(r, true);
    }

    internal static int Bits(float f) => BitConverter.SingleToInt32Bits(f);

    internal static List<object?> Floats(IEnumerable<float> v) => v.Select(x => (object?)x).ToList();

    internal static List<object?> Ints(IEnumerable<int> v) => v.Select(x => (object?)x).ToList();

    /// <summary>A record tree as JSON that <see cref="Unpack"/> reads back with the same value types. Floats are
    /// {"$f": bits}, byte blocks {"$b": base64}, nested objects {"$o": record}; <paramref name="skip"/> are the fields
    /// the writer sets itself (agent references).</summary>
    internal static JsonNode? Pack(object? v, params string[] skip) => v switch
    {
        null => null,
        int i => JsonValue.Create(i),
        string s => JsonValue.Create(s),
        float f => new JsonObject { ["$f"] = BitConverter.SingleToInt32Bits(f) },
        byte[] b => new JsonObject { ["$b"] = Convert.ToBase64String(b) },
        List<object?> l => new JsonArray(l.Select(x => Pack(x, skip)).ToArray()),
        Ref { Target: { } t } => new JsonObject { ["$o"] = Pack(t, skip) },
        Ref => null,
        Rec r => new JsonObject(r.Where(p => p.Key is not ("_id" or "_at") && !skip.Contains(p.Key))
            .Select(p => KeyValuePair.Create(p.Key, Pack(p.Value, skip)))),
        _ => throw new InvalidDataException($"SaveRecords.Pack: a {v.GetType().Name}"),
    };

    internal static object? Unpack(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array) return e.EnumerateArray().Select(Unpack).ToList();
        if (e.ValueKind != JsonValueKind.Object) return Value(e);
        if (e.TryGetProperty("$f", out var f)) return BitConverter.Int32BitsToSingle(f.GetInt32());
        if (e.TryGetProperty("$b", out var b)) return b.GetBytesFromBase64();
        if (e.TryGetProperty("$o", out var o)) return new Ref((Rec)Unpack(o)!, true);
        return Fields(e.EnumerateObject().Select(p => (p.Name, Unpack(p.Value))).ToArray());
    }

    internal static List<object?> Pair(object? a, object? b) => new() { a, b };

    internal static List<object?> IntList(IEnumerable<int> v) => v.Select(x => (object?)x).ToList();

    internal static object? Or(Rec r, string key, object? otherwise) => r.TryGetValue(key, out var v) ? v : otherwise;

    /// <summary>An int the engine reads as a truth value: kept as copied while it still says the same.</summary>
    internal static void Flag(Rec r, string key, bool value)
    {
        if (r.TryGetValue(key, out var was) && ((int)was! != 0) != value) r[key] = value ? 1 : 0;
    }

    internal static void Set(Rec r, string key, object? value) { if (r.ContainsKey(key)) r[key] = value; }

    internal static List<object?> Vec(float x, float y) => [x, y];
}
