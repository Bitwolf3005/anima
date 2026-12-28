using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Files{
    /// <summary>A number, a variable reference (bare or <c>layer_var</c>), or <c>Op(a,b)</c>.</summary>
    public sealed class MngExpr
    {
        public double Const;
        public string? Ref;
        public MngOp Op;
        public MngExpr? A, B;
    }
}
