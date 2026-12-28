using System;

namespace Anima.C2E.Life.Brain{
    /// <summary>What an SVRule may change on the tract it runs for (opcodes 43, 44, 57-62;
    /// only tracts with the reinforcement flag act on them).</summary>
    public interface IReinforcementTarget
    {
        bool Reinforces { get; }
        float StToLtRate { get; set; }
        ReinforcementDetails Reward { get; }
        ReinforcementDetails Punish { get; }
    }
}
