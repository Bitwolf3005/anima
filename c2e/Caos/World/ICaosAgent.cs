using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>What a script can see of an agent. The host (the terrarium) implements it.</summary>
public interface ICaosAgent
{
    int Family { get; }
    int Genus { get; }
    int Species { get; }
    int Unid { get; }
    /// <summary>False once killed: a handle to a dead agent reads as NULL (AgentHandle).</summary>
    bool Alive { get; }
    /// <summary>Agent+0xB7D: KILL OWNR ran, the agent is killed after its turn (AgentManager::UpdateAllAgents).</summary>
    bool Dying => false;
    /// <summary>Agent+0xA8C clear (PAUS 1): no update, no messages, no scripts for every agent (see the host's agent).</summary>
    bool Paused => false;
    /// <summary>OV00-OV99.</summary>
    CaosVar[] OV { get; }
    /// <summary>A creature's attention (Creature::GetItAgent @0041B450, AgentFacultyInterface at Creature+0xCD0, slot +4);
    /// null for other agents. StartScriptExecuting @004C74A0 copies it into _IT_ once, when a script starts.</summary>
    ICaosAgent? ItAgent => null;
    /// <summary>The creature flag (Agent+0xC88 bit 0x20, AgentHandle::IsCreature @0049D260): a creature agent,
    /// whatever its family or life state.</summary>
    bool IsCreature => false;
    /// <summary>TYPE's answer for an agent (AgentHandlers::IntegerRV_TYPE @00457400): 7 creature, 6 vehicle,
    /// 5 compound, 4 pointer, 3 simple, tested in that order; -2 for none of them.</summary>
    int AgentType => IsCreature ? 7 : 3;
}
