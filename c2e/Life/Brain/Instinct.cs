using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    /// <summary>An instinct waiting to be processed while dreaming (Instinct.obj).</summary>
    public sealed class Instinct
    {
        /// <summary>3 inputs: neuron and lobe token ("****" = unused; decn is "verb" and
        /// attn is "noun").</summary>
        public readonly (int Neuron, string Lobe)[] Inputs = new (int, string)[3];
        public int Action;          // decision neuron
        public int Drive;
        public float Reinforcement;
    }
}
