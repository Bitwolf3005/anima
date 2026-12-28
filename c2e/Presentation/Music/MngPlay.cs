using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Presentation{
    public readonly struct MngPlay
    {
        public readonly double Time; public readonly string Track, Layer, Wave; public readonly double Volume, Pan;
        public readonly bool Loop;   // a LoopLayer's start: the live volume is in MngPlayer.Loops
        /// <summary>Volume: stage x layer, without the track's fade (<see cref="MngPlayer.FadeScale"/>).</summary>
        public MngPlay(double t, string track, string layer, string wave, double vol, double pan, bool loop = false)
        { Time = t; Track = track; Layer = layer; Wave = wave; Volume = vol; Pan = pan; Loop = loop; }
    }
}
