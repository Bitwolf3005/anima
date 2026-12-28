using System;

namespace Anima.C2E.Life{
    /// <summary>
    /// Floating point as the original engine does it. The engine computes on the x87 stack
    /// with 53-bit precision (what MSVC's runtime sets), so intermediate values are doubles,
    /// and it rounds to a 32-bit float whenever it stores to memory. The code in this library
    /// does the same: it computes in <c>double</c> and casts to <c>float</c> exactly where the
    /// engine stores. Never chain arithmetic on <c>float</c> operands directly: C# then rounds
    /// after every operation, which the engine does not.
    /// </summary>
    public static class Fp
    {
        /// <summary>FISTP with the default rounding mode (round half to even). Out of range or
        /// NaN gives the x87 "integer indefinite", 0x80000000.</summary>
        public static int Fist(double x)
        {
            if (double.IsNaN(x) || x >= 2147483647.5 || x < -2147483648.5)
                return int.MinValue;
            return (int)Math.Round(x, MidpointRounding.ToEven);
        }

        /// <summary>__ftol: truncate toward zero; out of range or NaN gives 0x80000000.</summary>
        public static int Ftol(double x)
        {
            if (double.IsNaN(x) || x >= 2147483648.0 || x <= -2147483649.0)
                return int.MinValue;
            return (int)x;
        }

        /// <summary>if v &gt; 1: 1, elif v &lt; -1: -1 (two FCOMs, so NaN passes through).</summary>
        public static double Clamp1(double v) => v > 1.0 ? 1.0 : v < -1.0 ? -1.0 : v;

        /// <summary>A float from its little-endian bit pattern.</summary>
        public static float FromBits(uint bits) =>
            BitConverter.Int32BitsToSingle(unchecked((int)bits));

        public static uint Bits(float f) => unchecked((uint)BitConverter.SingleToInt32Bits(f));

        /// <summary>Equal as the checks compare: bit-identical values, or both NaN.</summary>
        public static bool Same(float a, float b) =>
            Bits(a) == Bits(b) || (float.IsNaN(a) && float.IsNaN(b));
    }
}
