using System;
using System.Collections.Generic;

namespace Anima.C2E.Presentation{
    /// <summary>Software mixer with DirectSound's volume and pan law: the same output on any host, and testable without
    /// an audio device. Not thread safe: play and mix from one thread.</summary>
    public sealed class Mixer
    {
        readonly List<Voice> voices = new List<Voice>();
        public readonly int Rate;
        public Mixer(int rate) { Rate = rate; }
        public int Voices => voices.Count;

        /// <summary>ConvertVolume @0052CC80: -5000 + 5000 sqrt(v), in -5000..0.</summary>
        public static int ConvertVolume(double v) =>
            Math.Min(0, Math.Max(-5000, -5000 + (int)Math.Round(5000 * Math.Sqrt(Math.Max(0, v)))));

        /// <summary>ConvertPan @0052CCD0: p * 10000.</summary>
        public static int ConvertPan(double p) => (int)(Math.Max(-1, Math.Min(1, p)) * 10000);

        public Voice Play(Sample sample, int volume, int pan, bool loop = false, double delaySeconds = 0)
        {
            var v = new Voice(sample, loop, (int)(Math.Max(0, delaySeconds) * Rate));
            v.Set(volume, pan);
            voices.Add(v);
            return v;
        }

        public void Stop(Voice v) { v.Done = true; voices.Remove(v); }
        public void StopAll() { foreach (var v in voices) v.Done = true; voices.Clear(); }

        /// <summary>The next outStereo.Length / 2 frames, interleaved left right.</summary>
        public void Mix(short[] outStereo)
        {
            int frames = outStereo.Length / 2;
            var sum = new float[frames * 2];
            foreach (var v in voices)
            {
                var s = v.Sample;
                int len = s.Frames;
                double step = (double)s.Rate / Rate;
                int i = Math.Min(v.Delay, frames);
                v.Delay -= i;
                for (; i < frames; i++)
                {
                    if (v.Pos >= len)
                    {
                        if (!v.Loop || len == 0) { v.Done = true; break; }
                        v.Pos -= len;
                    }
                    int k = (int)v.Pos * s.Channels;
                    sum[2 * i] += s.Data[k] * v.Left;
                    sum[2 * i + 1] += s.Data[k + s.Channels - 1] * v.Right;
                    v.Pos += step;
                }
            }
            voices.RemoveAll(v => v.Done);
            for (int k = 0; k < sum.Length; k++)
                outStereo[k] = (short)(Math.Max(-1f, Math.Min(1f, sum[k])) * 32767);
        }
    }
}
