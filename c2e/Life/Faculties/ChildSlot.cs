using System;
using System.Collections.Generic;
using System.Text;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Life.Faculties{
    /// <summary>A filled genome slot past slot 0: a child being carried.</summary>
    public sealed class ChildSlot
    {
        public string Moniker = "";
        /// <summary>The child's genome as a .gen file ("dna3" then the genes); null when only
        /// the moniker is known (a restored older save).</summary>
        public byte[]? Genome;
    }
}
