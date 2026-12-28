using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>Messages to agents: the message queue, delivery to an agent's script, the bite counts, and the creatures' body actions.</summary>
public sealed partial class C2EWorld
{
    /// <summary>The body actions (BYIT, reach, APPR, WALK).</summary>
    public BodyActions Actions => _actions ??= new(this);
    BodyActions? _actions;

    public long It(Creature c) => Get(c.State.It) != null ? c.State.It : 0;


    public partial void Message(long to, int msg, long from, int p1, int p2) => Messages.Add((to, msg, from, p1, p2));

    /// <summary>Sweep probe (not saved): messages creatures sent to scripted agents and bites of any agent, by "creature genus species:message".</summary>
    public readonly Dictionary<string, int> CreatureScriptMsgs = new();

    /// <summary>A message reaches an agent: its script, our way.</summary>
    /// <summary>The message written with no delay, then the due messages handled.</summary>
    void DeliverNow(Agent to, int msg, Agent? from, int p1, int p2)
    {
        Scripting!.Message(to, from, msg, EngineValue.Of(p1), EngineValue.Of(p2), 0);
        Scripting.HandleMessages();
    }

    internal void Deliver(long to, int msg, long from, int p1 = 0, int p2 = 0)
    {
        var a = Get(to);
        if (a == null) return;
        var sender = Get(from);
        Creature? c = sender != null && Creatures.TryGetValue(from, out var cc) ? cc : null;

        if (msg == 4)                                                               // pick up: HandlePickup (ScriptPickup)
        {
            if (sender != null) Carrying.ScriptPickup(a, sender, 4, EngineValue.Of(p1), EngineValue.Of(p2));
            return;
        }
        if (msg == 5)                                                               // dropped
        {   // HandleDrop: from whoever carries it, no BHVR test (ScriptPickup)
            if (sender != null) Carrying.ScriptPickup(a, sender, 5, EngineValue.Of(p1), EngineValue.Of(p2));
            return;
        }
        if (c != null && (a.Scripted || msg == 12)) { string k = $"{NameOf(c)} {a.Genus} {a.Species}:{msg}"; CreatureScriptMsgs[k] = CreatureScriptMsgs.GetValueOrDefault(k) + 1; }
        if (a.Kind == Kind.Creature)                                                // its scrp 4 scripts
        {   // Agent::HandleMessage @0048D2D0 (Creature overrides only HandlePickup), as for scripted agents
            DeliverNow(a, msg, sender, p1, p2);
            return;
        }
        if (a.Scripted && Scripting != null)                                        // its .cos scripts
        {
            if (msg == 12 && a.Kind == Kind.Fruit) CountBite(a);
            DeliverNow(a, msg, sender, p1, p2);
        }
    }

    /// <summary>A bite (message 12) at a scripted food: carrot, pie count as food (fat); star seed as a seed; the rest as fruit.</summary>
    internal void CountBite(Agent a)
    {
        if (a.Genus == 11) FoodEaten++; else if (a.Genus == 3) SeedsEaten++; else FruitEaten++;
        ScriptBites++;
    }
}
