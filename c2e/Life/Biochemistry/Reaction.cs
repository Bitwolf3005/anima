using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>A reaction: r1 * R1 + r2 * R2 -> p1 * P1 + p2 * P2 at a rate.</summary>
    public sealed class Reaction
    {
        public float R1Amount, R2Amount, P1Amount, P2Amount;
        public int R1, R2, P1, P2;
        /// <summary>A locus (reaction-rate receptors write it).</summary>
        public readonly Locus Rate = new Locus();
    }
}
