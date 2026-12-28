using Anima.C2E.Game;
using Anima.C2E.Caos;
using System.Globalization;
using System.Text.Json;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.Terrarium;

/// <summary>A check tool: the fields in which two record trees differ.</summary>
public static class SaveDiff
{
    /// <summary>The fields in which two record trees differ, as paths with their indices dropped, each with how often
    /// and one example. Keys starting with "_" are the reader's own.</summary>
    public static SortedDictionary<string, (int Count, string Example)> Diff(object? want, object? got, string root = "map",
        Func<Rec, long?>? unidOf = null)       // set when the two sides are different trees: agents compared by UNID
    {
        var found = new SortedDictionary<string, (int, string)>(StringComparer.Ordinal);
        var seen = new HashSet<Rec>(ReferenceEqualityComparer.Instance);
        var twin = new Dictionary<Rec, Rec>(ReferenceEqualityComparer.Instance);
        var back = new Dictionary<Rec, Rec>(ReferenceEqualityComparer.Instance);
        static string Text(object? v) => v is float f ? f.ToString("R", CultureInfo.InvariantCulture)
            : v is System.Collections.ICollection c ? $"[{c.Count}]" : v?.ToString() ?? "null";
        void Differ(string path, object? a, object? b)
        {
            var (n, ex) = found.GetValueOrDefault(path);
            found[path] = (n + 1, ex ?? $"{Text(a)} / {Text(b)}");
        }
        void Walk(string path, object? a, object? b)
        {
            switch (a, b)
            {
                case (Rec x, Rec y):
                    if (twin.TryGetValue(x, out var was) && !ReferenceEquals(was, y)
                        || back.TryGetValue(y, out var of) && !ReferenceEquals(of, x)) Differ(path + ".shared", a, b);
                    (twin[x], back[y]) = (y, x);
                    if (!seen.Add(x)) return;
                    foreach (var k in x.Keys.Union(y.Keys).Where(k => !k.StartsWith('_')))
                        Walk($"{path}.{k}", x.GetValueOrDefault(k), y.GetValueOrDefault(k));
                    break;
                case (List<object?> x, List<object?> y):
                    if (x.Count != y.Count) Differ(path + ".count", x.Count, y.Count);
                    for (int i = 0; i < Math.Min(x.Count, y.Count); i++) Walk(path + "[]", x[i], y[i]);
                    break;
                // a pointer to an agent: which agent it is, not its fields
                case (Ref { Target: { } x }, Ref { Target: { } y }) when x.GetValueOrDefault("_class") is "SimpleAgent" or "CompoundAgent" or "Vehicle" or "PointerAgent" or "SkeletalCreature":
                    if (unidOf == null ? !ReferenceEquals(x, y) : unidOf(x) != unidOf(y)) Differ(path, a, b);
                    break;
                case (Ref { Target: { } x }, Ref { Target: { } y }): Walk(path, x, y); break;
                case (Var x, Var y): Walk(path, x.Value, y.Value); if (x.Flag != y.Flag) Differ(path + ".flag", x.Flag, y.Flag); break;
                case (byte[] x, byte[] y): if (!x.AsSpan().SequenceEqual(y)) Differ(path, a, b); break;
                case (float x, float y) when BitConverter.SingleToInt32Bits(x) != BitConverter.SingleToInt32Bits(y):
                    Differ(path, a, b); break;
                case (float, float): break;
                // a float pointer: the same field of the record that stands for the other's (walked earlier, targets first)
                case (FloatPtr x, FloatPtr y):
                    if (x.Key != y.Key || x.Index != y.Index || (x.Owner == null) != (y.Owner == null)
                        || x.Owner != null && (!twin.TryGetValue(x.Owner, out var its) || !ReferenceEquals(its, y.Owner))) Differ(path, x.Key, y.Key);
                    break;
                default:
                    if (!Equals(a, b)) Differ(path, a, b);
                    break;
            }
        }
        Walk(root, want, got);
        return found;
    }
}
