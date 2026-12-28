namespace Anima.C2E.Caos;

/// <summary>An agent that runs scripts: its VM stack and timer live in <see cref="Scripts"/>.</summary>
public interface ICaosScripted : ICaosAgent
{
    AgentScripts Scripts { get; }
    /// <summary>BHVR (Agent+0xB68): which messages creatures may send it (1 activate 1, 2 activate 2, 4 hit, 8 pickup, 0x10 eat, 0x20 ... see HandleMessage).</summary>
    int Bhvr { get; }

    // the runtime error dialog's effects on the agent (Agent::HandleRunError @004937E0)
    /// <summary>Freeze Agent: Agent+0xA8C cleared (as PAUS 1).</summary>
    void Freeze() { }
    /// <summary>Kill Agent, and WOLF 8: +0xB7D and StopAllScripts (as KILL OWNR); the pointer is left alone.</summary>
    void KillOnError() { }
    /// <summary>Pause Game: SetGameTicking(false).</summary>
    void PauseGame() { }
    /// <summary>The dialog's "Move camera to agent" box (only for an agent in a metaroom).</summary>
    void MoveCameraHere() { }
}
