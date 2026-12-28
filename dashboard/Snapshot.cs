using System.Text;
using System.Text.Json;
using Anima.C2E.Life.Faculties;

namespace Anima.Dashboard;

/// <summary>
/// The JSON the page draws. Building it only reads the creature: no faculty methods with side
/// effects, no random draws (checked by <c>--verify</c>).
///
/// <c>/api/info</c> is what does not change between updates (names, the lobes' places);
/// <c>/api/state</c> is the creature now, plus the chosen chemicals since an update number.
/// A live-engine source can produce the same two documents later.
/// </summary>
static class Snapshot
{
    static readonly string[] LifeStates = { "zombie", "alive", "asleep", "dreaming", "unconscious", "dead" };
    static readonly string[] Stages = { "baby", "child", "adolescent", "youth", "adult", "old", "senile" };
    static readonly string[] Expressions = { "normal", "happy", "sad", "angry", "scared", "sleepy" };

    // LinguisticFaculty's list order (Verbs .. NiceDrives)
    static readonly string[] WordLists = { "verbs", "nouns", "drives", "specials", "qualifiers", "personal", "nice drives" };

    static string Write(Action<Utf8JsonWriter> body)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) body(w);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    static void Num(Utf8JsonWriter w, double v)
    {
        if (double.IsFinite(v)) w.WriteNumberValue(v);
        else w.WriteStringValue(v.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static void Num(Utf8JsonWriter w, float v)
    {
        if (float.IsFinite(v)) w.WriteNumberValue(v);
        else w.WriteStringValue(v.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static void Strings(Utf8JsonWriter w, string name, IEnumerable<string> items)
    {
        w.WriteStartArray(name);
        foreach (string s in items) w.WriteStringValue(s);
        w.WriteEndArray();
    }

    public static string Info(Watched sim) => Write(w =>
    {
        Creature c = sim.C;
        Names n = sim.Names;
        w.WriteStartObject();
        w.WriteString("source", sim.Source);
        w.WriteString("genome", sim.Genome);
        w.WriteString("name", sim.Name);
        w.WriteNumber("sex", c.Life.Sex);
        Strings(w, "chemicals", n.Chemicals);
        Strings(w, "drives", n.Drives);
        Strings(w, "stages", Stages);
        Strings(w, "lifeStates", LifeStates);
        Strings(w, "expressions", Expressions);
        Strings(w, "wordLists", WordLists);
        w.WriteStartArray("lobes");
        foreach (var l in c.ClassicBrain.Lobes)
        {
            w.WriteStartObject();
            w.WriteString("token", l.Name);
            w.WriteString("name", n.LobeName(l.Name));
            w.WriteNumber("x", l.X); w.WriteNumber("y", l.Y);
            w.WriteNumber("w", l.Width); w.WriteNumber("h", l.Height);
            w.WriteNumber("tissue", l.Tissue);
            w.WriteStartArray("colour");
            foreach (byte b in l.Colour) w.WriteNumberValue(b);
            w.WriteEndArray();
            Strings(w, "neurons", n.NeuronNames(l.Name, l.Neurons.Count));
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("tracts");
        foreach (var t in c.ClassicBrain.Tracts)
        {
            w.WriteStartObject();
            w.WriteString("name", t.Name);
            w.WriteString("src", t.SrcLobe.Name);
            w.WriteString("dst", t.DstLobe.Name);
            w.WriteNumber("dendrites", t.Dendrites.Count);
            w.WriteBoolean("reinforces", t.Reinforces);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        // the creature's own stimulus genes: what each would do
        w.WriteStartArray("stimuli");
        for (int g = 0; g < c.Sensory.Stimuli.Length; g++)
        {
            Stimulus? s = c.Sensory.Stimuli[g];
            if (s == null) continue;
            w.WriteStartObject();
            w.WriteNumber("gene", g);
            w.WriteString("label", Names.Stimuli.TryGetValue(g, out var lab) ? lab : $"stimulus {g}");
            w.WriteNumber("significance", s.NounStrength);
            w.WriteNumber("verb", s.Verb);
            w.WriteStartArray("chemicals");
            foreach (var (ch, amt) in s.Chemicals)
            {
                if (ch == 0) continue;
                w.WriteStartArray();
                w.WriteNumberValue(ch);
                Num(w, amt);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    });

    /// <param name="since">send chemical samples for updates after this one</param>
    /// <param name="chems">which chemicals to send samples of</param>
    /// <param name="neuronVar">which of the 8 neuron variables to send for each lobe</param>
    /// <param name="eventsSince">send log lines and pokes after these sequence numbers</param>
    /// <param name="log">the world's log lines (id, sequence number, tick, text)</param>
    public static string State(Watched sim, uint tick, bool running, double ticksPerSecond,
                               IEnumerable<(long Id, long Seq, uint Tick, string Text)> log,
                               long since, int[] chems, int neuronVar, long eventsSince, long pokesSince) => Write(w =>
    {
        Creature c = sim.C;
        Names n = sim.Names;
        var life = c.Life;
        w.WriteStartObject();
        w.WriteNumber("tick", tick);
        w.WriteNumber("updates", sim.Updates);
        w.WriteBoolean("running", running);
        w.WriteNumber("ticksPerSecond", ticksPerSecond);
        w.WriteNumber("idum", c.Engine.Idum);

        w.WriteStartObject("life");
        w.WriteNumber("stage", life.Stage);
        w.WriteNumber("age", life.Age);
        w.WriteNumber("state", (int)life.State);
        w.WriteNumber("sex", life.Sex);
        w.WriteBoolean("born", life.Born);
        w.WriteBoolean("fertile", c.Reproductive.Fertile);
        w.WriteBoolean("pregnant", c.IsPregnant());
        w.WriteNumber("expression", c.State.FacialExpression);
        w.WriteNumber("eyes", c.State.EyeState);
        w.WriteString("animation", c.State.Animation);
        w.WriteStartArray("ageing");
        foreach (var a in life.Ageing) Num(w, a.Value);
        w.WriteEndArray();
        w.WritePropertyName("die"); Num(w, life.Die.Value);
        w.WritePropertyName("airQuality"); Num(w, c.State.AirQuality.Value);
        w.WriteEndObject();

        w.WriteStartArray("drives");
        foreach (var d in c.State.Drives) Num(w, d.Value);
        w.WriteEndArray();
        w.WriteStartArray("chemicals");
        foreach (float v in c.Biochemistry.Concentrations) Num(w, v);
        w.WriteEndArray();

        // the brain's choices
        var attn = c.ClassicBrain.GetLobe("attn");
        var decn = c.ClassicBrain.GetLobe("decn");
        int aw = attn?.Winner ?? 0, dw = decn?.Winner ?? 0;
        w.WriteStartObject("brain");
        w.WriteNumber("attention", aw);
        w.WriteString("attentionName", n.NeuronNames("attn", aw + 1)[aw]);
        w.WriteNumber("decision", dw);
        w.WriteString("decisionName", n.ActionOfNeuron(dw));
        w.WriteNumber("motorDecision", c.Motor.Decision);
        w.WriteNumber("involuntary", c.Motor.Involuntary);
        w.WriteNumber("forcedAttention", c.Motor.ForcedAttention);
        w.WriteNumber("forcedDecision", c.Motor.ForcedDecision);
        w.WriteNumber("it", c.State.It);
        w.WriteBoolean("introspective", c.State.Introspective);
        w.WriteBoolean("instincts", c.ClassicBrain.ProcessingInstincts);
        w.WriteNumber("neuronVar", neuronVar);
        w.WriteStartArray("lobes");
        foreach (var l in c.ClassicBrain.Lobes)
        {
            w.WriteStartObject();
            w.WriteNumber("winner", l.Winner);
            w.WriteStartArray("v");
            foreach (var nr in l.Neurons) Num(w, nr.States[neuronVar]);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();

        // speech: each word list, [spoken, platonic, strength] per word
        var lf = c.Linguistic;
        w.WriteStartArray("words");
        for (int list = 0; list < lf.Words.Length; list++)
        {
            w.WriteStartArray();
            foreach (var word in lf.Words[list])
            {
                w.WriteStartArray();
                w.WriteStringValue(word.Spoken); w.WriteStringValue(word.Platonic); Num(w, word.Strength);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        w.WriteEndArray();

        // friend-or-foe memory: one slot per forf neuron but the last
        var se = c.Sensory;
        var forf = c.ClassicBrain.GetLobe("forf");
        w.WriteStartArray("friends");
        for (int i = 0; i < se.Friends.Count; i++)
        {
            w.WriteStartObject();
            w.WriteNumber("agent", se.Friends[i]);
            w.WriteString("moniker", se.FriendMonikers[i]);
            w.WriteNumber("lastSeen", se.FriendLastSeen[i]);
            w.WriteStartArray("forf");
            if (forf != null && i < forf.Neurons.Count)
                foreach (float v in forf.Neurons[i].States) Num(w, v);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteStartArray("organs");
        foreach (var o in c.ClassicBiochemistry.Organs)
        {
            w.WriteStartObject();
            w.WritePropertyName("initial"); Num(w, o.InitialLifeForce);
            w.WritePropertyName("short"); Num(w, o.ShortTermLifeForce);
            w.WritePropertyName("long"); Num(w, o.LongTermLifeForce);
            w.WritePropertyName("clock"); Num(w, o.ClockRate.Value);
            w.WritePropertyName("injury"); Num(w, o.InjuryLocus.Value);
            w.WriteBoolean("alive", o.IsAlive);
            w.WriteBoolean("energyOk", o.EnergyOk);
            w.WriteNumber("receptors", o.ReceptorCount);
            w.WriteNumber("emitters", o.Emitters.Count);
            w.WriteNumber("reactions", o.Reactions.Count);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        // chemical history: one sample per update, at most the last HistoryLength
        long first = Math.Max(Math.Max(since + 1, sim.Updates - Watched.HistoryLength), 0);
        w.WriteStartObject("history");
        w.WriteNumber("from", first);
        w.WriteStartArray("ticks");
        for (long u = first; u < sim.Updates; u++) w.WriteNumberValue(sim.HistoryTick[u % Watched.HistoryLength]);
        w.WriteEndArray();
        w.WriteStartObject("series");
        foreach (int ch in chems)
        {
            if (ch < 0 || ch > 255) continue;
            w.WriteStartArray(ch.ToString());
            for (long u = first; u < sim.Updates; u++) Num(w, sim.History[u % Watched.HistoryLength][ch]);
            w.WriteEndArray();
        }
        w.WriteEndObject();
        w.WriteEndObject();

        w.WriteStartArray("events");
        foreach (var (id, seq, lt, text) in log)
        {
            if (seq <= eventsSince) continue;
            w.WriteStartObject();
            w.WriteNumber("id", id); w.WriteNumber("seq", seq); w.WriteNumber("tick", lt); w.WriteString("text", text);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteStartArray("pokes");
        foreach (var p in sim.Pokes)
        {
            if (p.Seq <= pokesSince) continue;
            w.WriteStartObject();
            w.WriteNumber("seq", p.Seq); w.WriteNumber("tick", p.Tick); w.WriteString("label", p.Label);
            w.WriteNumber("more", p.MoreChanges);
            w.WriteStartArray("changes");
            foreach (var ch in p.Changes)
            {
                w.WriteStartArray();
                w.WriteStringValue(ch.What); Num(w, ch.Before); Num(w, ch.After);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    });
}
