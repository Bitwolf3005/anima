using System;
using System.Text;

namespace Anima.C2E.Life.Genetics{
    /// <summary>The result of <see cref="Crossover.Cross"/>: the child's genome bytes (from the
    /// first "gene" to "gend" inclusive), and the two counters the engine keeps on the child's
    /// Genome (+0x38 mutations, +0x3C crossovers).</summary>
    public sealed class CrossResult
    {
        public byte[] Child = Array.Empty<byte>();
        public int Mutations, Crossovers;
        /// <summary>Not engine state: how often a gene was duplicated or cut (for coverage).</summary>
        public int Duplications, Cuts;
    }
}
