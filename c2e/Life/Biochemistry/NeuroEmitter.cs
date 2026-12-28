using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>A neuroemitter: samples three loci (normally neuron states) and emits up to
    /// four chemicals in proportion to their product. Shipped genomes never express one.</summary>
    public sealed class NeuroEmitter
    {
        public float SampleRate, Accumulator;
        public readonly LocusRef[] Inputs = new LocusRef[3];
        /// <summary>The (tissue, locus) codons the inputs were bound from (organ 1, kind 0).</summary>
        public readonly (int Tissue, int Locus)[] InputCodons = new (int, int)[3];
        public readonly (int Chemical, float Amount)[] Outputs = new (int, float)[4];
    }
}
