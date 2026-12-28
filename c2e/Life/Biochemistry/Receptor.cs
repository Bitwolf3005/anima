using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>A receptor: sets a locus from a chemical's level (Receptor.obj).</summary>
    public sealed class Receptor
    {
        public int Organ, Tissue, Locus, Chemical;
        public float Threshold, Nominal, Gain;
        /// <summary>1 = inverted (subtracts), 2 = digital (gain instead of gain * signal).</summary>
        public int Flags;
        public LocusRef Target;
        /// <summary>Bound to its organ's clock rate: it also runs on ticks between bioticks.</summary>
        public bool ClockRateReceptor;
    }
}
