using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>An emitter: emits a chemical from a locus's value (Emitter.obj).</summary>
    public sealed class Emitter
    {
        public int Organ, Tissue, Locus, Chemical;
        public float Threshold;
        /// <summary>1 / sample rate codon: added to the accumulator each biotick.</summary>
        public float Rate;
        public float Accumulator;
        public float Gain;
        /// <summary>1 = clear the source after emitting, 2 = digital, 4 = invert the source.</summary>
        public int Flags;
        public LocusRef Source;
    }
}
