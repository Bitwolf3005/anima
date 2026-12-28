using System.Collections.Generic;

namespace Anima.C2E.Life.Brain{
    public sealed class Dendrite
    {
        public int Id;
        public Neuron Src, Dst;
        /// <summary>8 weights (0 short-term, 1 long-term, ...).</summary>
        public float[] Weights = new float[8];

        public Dendrite(int id, Neuron src, Neuron dst) { Id = id; Src = src; Dst = dst; }
    }
}
