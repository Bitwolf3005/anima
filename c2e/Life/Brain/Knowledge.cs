using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>What the knowledge pass learnt for one drive.</summary>
    public struct Knowledge
    {
        public int AttentionWinner, DecisionWinner;
        public float DecisionState;
    }
}
