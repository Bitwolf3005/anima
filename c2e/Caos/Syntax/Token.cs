using System.Buffers.Binary;
using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>One token from the CAOS lexer: its kind and its text or number.</summary>
readonly record struct Token(Tk Type, string Text = "", int I = 0, float F = 0);
