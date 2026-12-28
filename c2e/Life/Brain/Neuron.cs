using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    public sealed class Neuron
    {
        public int Id;
        /// <summary>8 state variables (0 state, 1 input, 2 output, 3 susceptibility, ...).</summary>
        public readonly float[] States = new float[8];

        public Neuron(int id) { Id = id; }
    }
}
