using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Files{
    /// <summary>Tokeniser (MusicScript::SubAdvance 0052FD40) and item parser.</summary>
    sealed class MngParser
    {
        readonly string s; int p;
        string tok = ""; char kind;   // 'w' word, 'n' number, '(' ')' '{' '}' ',' '=' and 'e' end
        public MngParser(string text) { s = text; Advance(); }

        void Advance()
        {
            while (p < s.Length)
            {
                if (char.IsWhiteSpace(s[p])) p++;
                else if (s[p] == '/' && p + 1 < s.Length && s[p + 1] == '/') { while (p < s.Length && s[p] != '\n') p++; }
                else break;
            }
            if (p >= s.Length) { kind = 'e'; tok = ""; return; }
            char c = s[p];
            if (char.IsLetter(c))
            {
                int b = p++;
                while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_')) p++;
                tok = s.Substring(b, p - b); kind = 'w';
            }
            else if (char.IsDigit(c) || c == '-' || c == '.')
            {
                int b = p++;
                while (p < s.Length && (char.IsDigit(s[p]) || s[p] == '.')) p++;
                tok = s.Substring(b, p - b); kind = 'n';
            }
            else if ("(){},=".IndexOf(c) >= 0) { tok = c.ToString(); kind = c; p++; }
            else throw new FormatException($"mng: unexpected '{c}' at {p}");
        }

        public List<MngNode> ParseItems(bool topLevel)
        {
            var list = new List<MngNode>();
            while (kind != 'e' && kind != '}')
            {
                if (kind != 'w') throw new FormatException($"mng: unexpected '{tok}'");
                var n = new MngNode { Name = tok }; Advance();
                if (kind == '=') { Advance(); n.Assign = ParseExpr(); }
                else
                {
                    if (kind == '(')
                    {
                        Advance();
                        while (kind != ')')
                        {
                            n.Args.Add(ParseExpr());
                            if (kind == ',') Advance(); else if (kind != ')') throw new FormatException("mng: bad argument list");
                        }
                        Advance();
                    }
                    if (kind == '{')
                    {
                        Advance();
                        n.Body = ParseItems(false);
                        if (kind != '}') throw new FormatException("mng: missing }");
                        Advance();
                    }
                }
                list.Add(n);
            }
            if (topLevel && kind == '}') throw new FormatException("mng: stray }");
            return list;
        }

        static readonly string[] OpNames = { "", "Add", "Subtract", "Multiply", "Divide", "Mod", "Div", "Random", "SineWave", "CosineWave", "Less", "LessEquals", "Greater", "GreaterEquals", "Equals" };

        MngExpr ParseExpr()
        {
            if (kind == 'n')
            {
                var e = new MngExpr { Const = double.Parse(tok, CultureInfo.InvariantCulture) }; Advance(); return e;
            }
            if (kind != 'w') throw new FormatException($"mng: bad expression at '{tok}'");
            string name = tok; Advance();
            int op = Array.IndexOf(OpNames, name);
            if (op > 0 && kind == '(')
            {
                Advance();
                var e = new MngExpr { Op = (MngOp)op, A = ParseExpr() };
                if (kind != ',') throw new FormatException("mng: operator needs two arguments");
                Advance(); e.B = ParseExpr();
                if (kind != ')') throw new FormatException("mng: missing )");
                Advance(); return e;
            }
            return new MngExpr { Ref = name };
        }
    }
}
