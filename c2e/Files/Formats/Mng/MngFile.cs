using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Anima.C2E.Files{
    /// <summary>A .mng file (MusicManager::LoadScrambled 0052DDC0): wave blobs plus the scrambled script.</summary>
    public sealed class MngFile
    {
        public string Text = "";
        public List<byte[]> Waves = new List<byte[]>();   // raw blobs (u32 fmt size, WAVEFORMAT, PCM)
        public List<string> WaveNames = new List<string>(); // by id = order of first Wave(name) in the script
        public List<MngNode> Items = new List<MngNode>();

        public static MngFile Load(string path) => Parse(File.ReadAllBytes(path));

        public static MngFile Parse(byte[] d)
        {
            var f = new MngFile();
            uint n = BitConverter.ToUInt32(d, 0), off = BitConverter.ToUInt32(d, 4), len = BitConverter.ToUInt32(d, 8);
            var sb = new StringBuilder();
            byte key = 5;
            for (uint i = 0; i < len; i++) { sb.Append((char)(d[off + i] ^ key)); key = (byte)(key - 0x3f); }
            f.Text = sb.ToString();
            for (int i = 0; i < n; i++)
            {
                uint o = BitConverter.ToUInt32(d, 12 + 8 * i), s = BitConverter.ToUInt32(d, 16 + 8 * i);
                var w = new byte[s]; Array.Copy(d, o, w, 0, s); f.Waves.Add(w);
            }
            f.Items = new MngParser(f.Text).ParseItems(topLevel: true);
            f.CollectWaves(f.Items);
            return f;
        }

        void CollectWaves(List<MngNode>? items)
        {
            if (items == null) return;
            foreach (var n in items)
            {
                if (n.Name == "Wave" && n.Args.Count > 0)
                {
                    string w = n.ArgName(0);
                    if (!WaveNames.Exists(x => string.Equals(x, w, StringComparison.OrdinalIgnoreCase))) WaveNames.Add(w);
                }
                CollectWaves(n.Body);
            }
        }

        public MngNode? Track(string name)
        {
            foreach (var n in Items) if (n.Name == "Track" && n.ArgName(0) == name) return n;
            return null;
        }
        public IEnumerable<MngNode> Tracks() { foreach (var n in Items) if (n.Name == "Track") yield return n; }
        public MngNode? Effect(string name)
        {
            foreach (var n in Items) if (n.Name == "Effect" && n.ArgName(0) == name) return n;
            return null;
        }
    }
}
