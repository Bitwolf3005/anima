using System;
using System.Collections.Generic;

namespace Anima.C2E.Presentation{
    /// <summary>One playing sound.</summary>
    public sealed class Voice
    {
        internal readonly Sample Sample;
        internal readonly bool Loop;
        internal int Delay;          // output frames still to wait
        internal double Pos;         // in sample frames
        internal float Left, Right;
        internal Voice(Sample s, bool loop, int delay) { Sample = s; Loop = loop; Delay = delay; }
        public bool Done { get; internal set; }

        /// <summary>DirectSound's SetVolume (hundredths of dB, -10000..0) and SetPan (-10000..10000: the other side is
        /// turned down by |pan|).</summary>
        public void Set(int volume, int pan)
        {
            Left = Gain(volume) * Gain(Math.Min(0, -pan));
            Right = Gain(volume) * Gain(Math.Min(0, pan));
        }

        static float Gain(int hundredths) => hundredths <= -10000 ? 0 : (float)Math.Pow(10, hundredths / 2000.0);
    }
}
