using System;
using System.Collections.Generic;

namespace Anima.C2E.Presentation{
    /// <summary>A PCM sound as floats, interleaved when stereo.</summary>
    public sealed class Sample
    {
        public readonly float[] Data;
        public readonly int Rate, Channels;
        public Sample(float[] data, int rate, int channels) { Data = data; Rate = rate; Channels = channels; }
        public int Frames => Data.Length / Channels;

        /// <summary>A RIFF .wav file, PCM 8 or 16 bit.</summary>
        public static Sample FromWav(byte[] file)
        {
            int channels = 1, rate = 22050, bits = 8;
            for (int at = 12; at + 8 <= file.Length;)
            {
                int size = BitConverter.ToInt32(file, at + 4);
                if (file[at] == 'f' && file[at + 1] == 'm')
                    (channels, rate, bits) = (BitConverter.ToInt16(file, at + 10), BitConverter.ToInt32(file, at + 12),
                                              BitConverter.ToInt16(file, at + 22));
                else if (file[at] == 'd' && file[at + 1] == 'a')
                {
                    int bytes = bits / 8, n = Math.Min(size, file.Length - at - 8) / bytes;
                    var s = new float[n - n % channels];
                    for (int k = 0; k < s.Length; k++)
                        s[k] = bits == 8 ? (file[at + 8 + k] - 128) / 128f : BitConverter.ToInt16(file, at + 8 + 2 * k) / 32768f;
                    return new Sample(s, rate, channels);
                }
                at += 8 + size + (size & 1);
            }
            return new Sample(Array.Empty<float>(), rate, channels);
        }

        /// <summary>An MNG wave blob: u32 fmt size, WAVEFORMAT, PCM (8 or 16 bit).</summary>
        public static Sample FromMngWave(byte[] blob)
        {
            int fmt = BitConverter.ToInt32(blob, 0);
            int channels = BitConverter.ToInt16(blob, 6), rate = BitConverter.ToInt32(blob, 8);
            int bits = BitConverter.ToInt16(blob, 18);
            int at = 4 + fmt, bytes = bits / 8, n = (blob.Length - at) / bytes;
            var s = new float[n - n % channels];
            for (int k = 0; k < s.Length; k++)
                s[k] = bits == 8 ? (blob[at + k] - 128) / 128f : BitConverter.ToInt16(blob, at + 2 * k) / 32768f;
            return new Sample(s, rate, channels);
        }
    }
}
