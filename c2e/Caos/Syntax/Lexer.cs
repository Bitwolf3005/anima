using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>Lexer::NextItem @00504370.</summary>
sealed class Lexer(byte[] src)
{
    readonly byte[] s = [.. src, 0];
    int p;
    public int Start { get; private set; }

    static readonly string[] CmpWords = ["eq", "ne", "gt", "lt", "ge", "le"];

    int C(int off = 0) => s[p + off];
    static bool IsSpace(int c) => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r';
    static bool IsCntrl(int c) => c < 0x20 || c == 0x7F;
    static bool IsDigit(int c) => c is >= '0' and <= '9';

    public void Backtrack() => p = Start;

    void Skip()
    {
        while (true)
        {
            while (IsSpace(C())) p++;
            if (C() != '*') return;
            p++;
            while (C() is not (0 or 10)) p++;
        }
    }

    int? SussChar()
    {
        int c = C();
        if (IsCntrl(c) || c is '\'' or '"') return null;
        p++;
        if (c != '\\') return c;
        int? e = C() switch { '"' => '"', '\'' => '\'', '0' => 0, '\\' => '\\', 'n' => 10, 'r' => 13, 't' => 9, _ => null };
        if (e != null) p++;
        return e;
    }

    public Token Next()
    {
        Skip();
        Start = p;
        int c = C();
        if (c == 0) return new(Tk.Eof);
        if (c is '.' or '-' || IsDigit(c)) return Decimal();
        if (c == '%')
        {
            p++;
            int v = 0, n = 0;
            while (C() is '0' or '1')
            {
                if (++n > 31) return new(Tk.Error);
                v = (v << 1) | (C() - '0');
                p++;
            }
            return new(Tk.Int, I: v);
        }
        if (c == '\'')
        {
            p++;
            int v;
            if (C() == '"') { v = '"'; p++; }
            else if (SussChar() is int sc) v = sc;
            else return new(Tk.Error);
            if (C() != '\'') return new(Tk.Error);
            p++;
            return new(Tk.Int, I: (sbyte)(byte)v);                 // signed char
        }
        if (c is '=' or '<' or '>')
        {
            int nxt = C(1);
            (int op, int n) = c == '=' ? (1, 1)
                : c == '<' && nxt == '>' ? (2, 2)
                : c == '<' && nxt == '=' ? (6, 2)
                : c == '>' && nxt == '=' ? (5, 2)
                : c == '>' ? (3, 1) : (4, 1);
            p += n;
            return new(Tk.Cmp, CaosSyntax.Latin1.GetString(s, p - n, n), op);
        }
        if (c == '"')
        {
            p++;
            var o = new List<byte>();
            while (C() != '"')
            {
                int ch = C();
                if (ch is 0 or 10) return new(Tk.Error, CaosSyntax.Latin1.GetString(o.ToArray()));
                if (ch == '\'') { o.Add((byte)ch); p++; continue; }
                if (SussChar() is not int v) return new(Tk.Error, CaosSyntax.Latin1.GetString(o.ToArray()));
                o.Add((byte)v);
            }
            p++;
            return new(Tk.String, CaosSyntax.Latin1.GetString(o.ToArray()));
        }
        if (c == '[') { p++; return new(Tk.LBracket); }
        if (c == ']') { p++; return new(Tk.RBracket); }
        int b = p;
        while (!IsSpace(C()) && C() is not (0 or '=' or '<' or '>')) p++;
        string text = CaosSyntax.Latin1.GetString(s, b, p - b);
        string low = text.ToLowerInvariant();
        int ci = Array.IndexOf(CmpWords, low);
        if (ci >= 0) return new(Tk.Cmp, text, ci + 1);
        if (low == "and") return new(Tk.Logic, text, 1);
        if (low == "or") return new(Tk.Logic, text, 2);
        return new(Tk.Symbol, text);
    }

    Token Decimal()
    {
        int b = p;
        if (C() == '-') p++;
        bool dot = false;
        while (true)
        {
            int c = C();
            if (c == '.') { if (dot) return new(Tk.Error, CaosSyntax.Latin1.GetString(s, b, p - b)); dot = true; }
            else if (!IsDigit(c)) break;
            p++;
        }
        string text = CaosSyntax.Latin1.GetString(s, b, p - b);
        if (dot)
        {
            double v = text is "-" or "." or "-." ? 0
                : double.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            return new(Tk.Float, text, F: (float)v);
        }
        ulong u = 0;                                  // wraps like the Python tool's int32 fold
        foreach (char ch in text) if (ch != '-') u = unchecked(u * 10 + (ulong)(ch - '0'));
        int i = unchecked((int)(uint)u);
        return new(Tk.Int, text, I: text.StartsWith('-') ? unchecked(-i) : i);
    }
}
