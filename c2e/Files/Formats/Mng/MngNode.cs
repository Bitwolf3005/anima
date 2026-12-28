using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Files{
    /// <summary>One script item: <c>Name</c>, optional <c>(args)</c>, optional <c>{ body }</c>, or <c>Name = expr</c>.</summary>
    public sealed class MngNode
    {
        public string Name = "";
        public List<MngExpr> Args = new List<MngExpr>();
        public List<MngNode>? Body;
        public MngExpr? Assign;
        public string ArgName(int i) => i < Args.Count ? Args[i].Ref ?? "" : "";
        public double ArgNum(int i, double dflt = 0) => i < Args.Count ? Args[i].Const : dflt;
        public IEnumerable<MngNode> Items(string name)
        {
            if (Body == null) yield break;
            foreach (var n in Body) if (n.Name == name) yield return n;
        }
        /// <summary>Last item with this name: the engine's keyword parsers replace an earlier one (MusicUpdatable::ParseWithScope deletes the old action).</summary>
        public MngNode? Item(string name) { MngNode? r = null; foreach (var n in Items(name)) r = n; return r; }
    }
}
