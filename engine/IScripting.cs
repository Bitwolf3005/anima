namespace Anima.Engine;

/// <summary>The world's scripting layer.</summary>
public interface IScripting
{
    /// <summary>The agent's scripting side, made on first use.</summary>
    IAgentScript Of(IAgent a);
    /// <summary>MESG WRIT: a message to <paramref name="to"/>, run after <paramref name="delay"/> ticks.</summary>
    void Message(IAgent to, IAgent? from, int msg, EngineValue p1, EngineValue p2, int delay);
    /// <summary>Drop the queued messages to or from a killed agent.</summary>
    void Forget(IAgent a);
    /// <summary>The event on every scripted agent at once.</summary>
    void ExecuteOnAll(int ev, IAgent? from, EngineValue p1, EngineValue p2, IEnumerable<IAgent> agents);
    /// <summary>The event on every scripted agent at the end of the tick.</summary>
    void ExecuteOnAllDeferred(int ev, IAgent? from, EngineValue p1, EngineValue p2);
    /// <summary>Run the deferred events queued this tick.</summary>
    void ExecuteDeferred(Func<IEnumerable<IAgent>> agents);
    /// <summary>The world's tick, as World::Load leaves it (the scripting layer's clock).</summary>
    void SetTick(int tick);
    /// <summary>Deliver the messages that are due (after every agent's update).</summary>
    void HandleMessages();
}
