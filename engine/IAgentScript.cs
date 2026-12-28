namespace Anima.Engine;

// The engine's seam to a scripting language. The engine never names CAOS: it fires events, sends
// messages and steps each agent's scripts through these interfaces, and reads its settings (DS's GAME "engine_*"
// variables) through IEngineSettings. A world with no scripting has all three null and ticks creatures, physics and CA.

/// <summary>An agent's scripting side, made when a script first touches the agent (<see cref="IScripting.Of"/>).</summary>
public interface IAgentScript
{
    /// <summary>ExecuteScriptForClassifier @00490F50 on the agent's own classifier: 0 started, 1 no such script, 2 refused.</summary>
    int Execute(int ev, IAgent? from, EngineValue p1, EngineValue p2);
    /// <summary>The same with another classifier's script (the pointer's 104/105 run the carried agent's).</summary>
    int ExecuteFor(int family, int genus, int species, int ev, IAgent? from, EngineValue p1, EngineValue p2);
    /// <summary>The end of Agent::Update: the timer, then one step of the running script.</summary>
    void Update();
    /// <summary>Agent::VmIsRunning @0048B3C0: a script is running.</summary>
    bool Running { get; }
    /// <summary>Agent::StopAllScripts @0048B910: every VM stopped, no LOCK test.</summary>
    void StopAll();
    /// <summary>The event of the running script, or -1.</summary>
    int RunningEvent { get; }
    /// <summary>Agent::HandleRunError for an error the engine raises outside a script.</summary>
    void RunError(int code, string message);
    /// <summary>The agent is killed: its variables cleared and its scripts stopped.</summary>
    void Kill();
}
