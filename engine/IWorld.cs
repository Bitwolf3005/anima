namespace Anima.Engine;

// The engine's own view of an agent and a world. The seams name these, never a C2E type, so a
// world model other than C2E's can sit behind them. C2E's Agent and C2EWorld implement them.

/// <summary>A world as the engine shell sees it: its agents, its clock and its scripting layer.</summary>
public interface IWorld
{
    /// <summary>The ticks run so far.</summary>
    uint Tick { get; }
    /// <summary>The agents in the world.</summary>
    IEnumerable<IAgent> Agents { get; }
    /// <summary>The live agent with this id, or null.</summary>
    IAgent? Find(long id);
    /// <summary>Remove the agent from the world.</summary>
    void Kill(IAgent a);
    /// <summary>One world tick.</summary>
    void RunTick();
    /// <summary>The scripting layer, or null for a world with none.</summary>
    IScripting? Scripting { get; }
    /// <summary>The engine settings, or null.</summary>
    IEngineSettings? Settings { get; }
}
