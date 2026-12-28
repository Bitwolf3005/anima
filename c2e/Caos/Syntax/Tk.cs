using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>The token kinds the CAOS lexer hands the compiler (Lexer, CaosCompiler).</summary>
enum Tk { Error, Eof, Symbol, Int, Float, String, Cmp, Logic, LBracket, RBracket }
