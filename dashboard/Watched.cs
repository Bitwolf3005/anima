using System.Text.Json;
using Anima.C2E.Life.Faculties;

namespace Anima.Dashboard;

/// <summary>
/// One creature as the inspector sees it: the creature, its names, a ring of its chemicals
/// after each update (for the plots) and the pokes done to it with what each changed. The
/// dashboard has one; the terrarium one per creature. Nothing here changes the
/// creature except <see cref="Apply"/>'s action.
/// </summary>
sealed class Watched
{
    public const int HistoryLength = 4000;

    public readonly Creature C;
    public readonly Names Names;
    public readonly string Genome, Name, Source;

    /// <summary>Updates recorded so far.</summary>
    public long Updates;
    public readonly float[][] History = new float[HistoryLength][];
    public readonly uint[] HistoryTick = new uint[HistoryLength];

    public sealed record Change(string What, double Before, double After);
    public sealed record Poke(long Seq, uint Tick, string Label, List<Change> Changes, int MoreChanges);
    public readonly List<Poke> Pokes = new();
    long _pokeSeq;

    public Watched(Creature c, Names names, string genome, string name, string source)
    {
        C = c;
        Names = names;
        Genome = genome;
        Name = name;
        Source = source;
    }

    /// <summary>Call after each update the creature ran, with the tick it ran in.</summary>
    public void Record(uint tick)
    {
        int slot = (int)(Updates % HistoryLength);
        var h = History[slot] ??= new float[256];
        Array.Copy(C.Biochemistry.Concentrations, h, 256);
        HistoryTick[slot] = tick;
        Updates++;
    }

    /// <summary>The history ring and the pokes, for the terrarium's <c>.inspect</c> file.
    /// Only filled slots are written, oldest first.</summary>
    public void Write(BinaryWriter o)
    {
        long n = Math.Min(Updates, HistoryLength);
        o.Write(Updates);
        for (long u = Updates - n; u < Updates; u++)
        {
            int slot = (int)(u % HistoryLength);
            o.Write(HistoryTick[slot]);
            foreach (float f in History[slot]) o.Write(f);
        }
        o.Write(_pokeSeq);
        o.Write(Pokes.Count);
        foreach (var p in Pokes)
        {
            o.Write(p.Seq); o.Write(p.Tick); o.Write(p.Label); o.Write(p.MoreChanges);
            o.Write(p.Changes.Count);
            foreach (var ch in p.Changes) { o.Write(ch.What); o.Write(ch.Before); o.Write(ch.After); }
        }
    }

    /// <summary>Reads what <see cref="Write"/> wrote, replacing this one's history and pokes.</summary>
    public void Read(BinaryReader i)
    {
        Updates = i.ReadInt64();
        long n = Math.Min(Updates, HistoryLength);
        for (long u = Updates - n; u < Updates; u++)
        {
            int slot = (int)(u % HistoryLength);
            HistoryTick[slot] = i.ReadUInt32();
            var h = History[slot] ??= new float[256];
            for (int k = 0; k < 256; k++) h[k] = i.ReadSingle();
        }
        _pokeSeq = i.ReadInt64();
        Pokes.Clear();
        for (int c = i.ReadInt32(); c > 0; c--)
        {
            long seq = i.ReadInt64(); uint tick = i.ReadUInt32(); string label = i.ReadString(); int more = i.ReadInt32();
            var changes = new List<Change>();
            for (int k = i.ReadInt32(); k > 0; k--) changes.Add(new Change(i.ReadString(), i.ReadDouble(), i.ReadDouble()));
            Pokes.Add(new Poke(seq, tick, label, changes, more));
        }
    }

    public Poke Apply(uint tick, string label, Action act)
    {
        var before = Capture();
        act();
        var after = Capture();
        var changes = new List<Change>();
        for (int i = 0; i < before.Count; i++)
            if (BitConverter.SingleToInt32Bits(before[i].V) != BitConverter.SingleToInt32Bits(after[i].V))
                changes.Add(new Change(before[i].What, before[i].V, after[i].V));
        changes.Sort((a, b) => Math.Abs(b.After - b.Before).CompareTo(Math.Abs(a.After - a.Before)));
        int more = Math.Max(0, changes.Count - 40);
        if (more > 0) changes.RemoveRange(40, more);
        var p = new Poke(++_pokeSeq, tick, label, changes, more);
        Pokes.Add(p);
        if (Pokes.Count > 50) Pokes.RemoveAt(0);
        return p;
    }

    /// <summary>The inspector's poke panel (<c>/api/poke</c>): stim, chem, sway, order or vocb,
    /// all from <paramref name="hand"/>.</summary>
    public Poke ApplyJson(JsonElement r, uint tick, long hand)
    {
        Creature c = C;
        string kind = r.GetProperty("kind").GetString()!;
        float F(string p, float d) => r.TryGetProperty(p, out var x) ? x.GetSingle() : d;
        int I(string p, int d) => r.TryGetProperty(p, out var x) ? x.GetInt32() : d;
        string S(string p) => r.TryGetProperty(p, out var x) ? x.GetString() ?? "" : "";
        switch (kind)
        {
            case "stim":                    // CAOS STIM WRIT from the hand
            {
                int gene = I("gene", 0);
                float strength = F("strength", 1f);
                string label = Names.Stimuli.TryGetValue(gene, out var l) ? l : $"stimulus {gene}";
                return Apply(tick, $"stimulus {gene} \"{label}\" x{strength} from the hand",
                             () => c.Stimulate(gene, strength, from: hand));
            }
            case "chem":                    // CAOS CHEM: add, clamped; no learning
            {
                int ch = I("chem", 0);
                float amount = F("amount", 0.1f);
                return Apply(tick, $"inject {amount:+0.###;-0.###} of {ch} {Names.Chemicals[ch]}",
                             () => c.AddChemical(ch, amount));
            }
            case "sway":                    // CAOS SWAY from the hand: a chemical change that teaches
            {
                int ch = I("chem", 0);
                float amount = F("amount", -0.1f);
                var st = new Stimulus { From = hand };
                st.Chemicals[0] = (ch, amount);
                return Apply(tick, $"sway {amount:+0.###;-0.###} of {ch} {Names.Chemicals[ch]} from the hand",
                             () => c.Stimulate(st));
            }
            case "order":                   // CAOS ORDR: the hand speaks
            {
                string text = S("text").ToLowerInvariant();
                return Apply(tick, $"the hand says \"{text}\"", () => c.Stimulate(Stimulus.Order(text, from: hand)));
            }
            case "vocb":                    // CAOS VOCB: every word known
                return Apply(tick, "vocb: every word known", () => c.Linguistic.LearnVocab(1, "hand", c.Engine.Speech));
            default: throw new ArgumentException("unknown poke");
        }
    }

    /// <summary>Every value a stimulus can change: chemicals, drives, neuron states and
    /// pending inputs, the motor faculty's forced choices, dendrite weights.</summary>
    List<(string What, float V)> Capture()
    {
        var l = new List<(string, float)>(4096);
        var bio = C.Biochemistry.Concentrations;
        for (int i = 0; i < 256; i++) l.Add(($"chemical {i} {Names.Chemicals[i]}", bio[i]));
        for (int i = 0; i < 20; i++) l.Add(($"drive {i} {Names.Drives[i]}", C.State.Drives[i].Value));
        foreach (var lobe in C.ClassicBrain.Lobes)
        {
            string tok = lobe.Name;
            var nn = Names.NeuronNames(tok, lobe.Neurons.Count);
            for (int n = 0; n < lobe.Neurons.Count; n++)
            {
                string who = nn[n].Length > 0 ? $"{tok}[{n} {nn[n]}]" : $"{tok}[{n}]";
                for (int v = 0; v < 8; v++) l.Add(($"{who} state {v}", lobe.Neurons[n].States[v]));
                if (n < lobe.Inputs.Length) l.Add(($"{who} pending input", lobe.Inputs[n]));
            }
        }
        l.Add(("motor forced attention", C.Motor.ForcedAttention));
        l.Add(("motor forced decision", C.Motor.ForcedDecision));
        l.Add(("life state", (float)C.Life.State));
        foreach (var t in C.ClassicBrain.Tracts)
            for (int d = 0; d < t.Dendrites.Count; d++)
                for (int v = 0; v < 8; v++)
                    l.Add(($"tract {t.Name} dendrite {d} weight {v}", t.Dendrites[d].Weights[v]));
        return l;
    }
}
