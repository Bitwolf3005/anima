using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

/// <summary>CAOS as the engine's scripting layer: <see cref="IScripting"/>, the GAME variables as
/// and <see cref="IEngineSettings"/> (the game files are the engine's <see cref="GameFiles"/>).</summary>
public sealed class CaosScripting(C2ECaos h) : IScripting, IEngineSettings
{
    public C2ECaos Host => h;
    public IAgentScript Of(IAgent a) => h.Of(a.AsAgent());
    ICaosAgent? From(IAgent? a) => a == null ? null : h.Of(a.AsAgent());

    public void Message(IAgent to, IAgent? from, int msg, EngineValue p1, EngineValue p2, int delay) =>
        h.World.WriteMessage(h.Of(to.AsAgent()), From(from), msg, h.Var(p1), h.Var(p2), delay);
    public void Forget(IAgent a) { if (a.AsAgent().Caos is { } sa) h.World.RemoveMessagesAbout(sa); }
    public void ExecuteOnAll(int ev, IAgent? from, EngineValue p1, EngineValue p2, IEnumerable<IAgent> agents) =>
        h.World.ExecuteOnAllAgents(ev, From(from), h.Var(p1), h.Var(p2), agents.Select(a => (ICaosScripted)a.AsAgent().Caos!));
    public void ExecuteOnAllDeferred(int ev, IAgent? from, EngineValue p1, EngineValue p2) =>
        h.World.ExecuteOnAllAgentsDeferred(ev, From(from), h.Var(p1), h.Var(p2));
    public void ExecuteDeferred(Func<IEnumerable<IAgent>> agents) =>
        h.World.ExecuteDeferred(() => agents().Select(a => (ICaosScripted)a.AsAgent().Caos!));
    public void SetTick(int tick) => h.World.Tick = tick;
    public void HandleMessages() => h.World.HandleMessages();

    public EngineValue Get(string name)
    {
        var game = h.World.Game;
        if (!game.TryGetValue(name, out var v)) game[name] = v = CaosVar.Of(0);
        return C2ECaos.Value(v);
    }
    public bool TryGet(string name, out EngineValue v)
    {
        bool found = h.World.Game.TryGetValue(name, out var cv);
        v = found ? C2ECaos.Value(cv!) : default;
        return found;
    }
    public void Set(string name, EngineValue v) => h.World.Game[name] = h.Var(v);
}
