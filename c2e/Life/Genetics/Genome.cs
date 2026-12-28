using System;

namespace Anima.C2E.Life.Genetics{
    /// <summary>The engine refuses to build a creature from this genome
    /// (GenomeInitFailedException).</summary>
    public sealed class GenomeInitFailedException : Exception
    {
        public GenomeInitFailedException(string message) : base(message) { }
    }

    /// <summary>
    /// Genome @00423C60 as the readers see it: a cursor over the raw .gen bytes ("dna3" then
    /// genes, each "gene" + header + payload, ending with "gend"), the creature's sex and
    /// variant, and the life stage being expressed. Codon reads wrap out-of-range values into
    /// the range, as the engine does.
    /// </summary>
    public sealed class Genome
    {
        static readonly uint Gene = BitConverter.ToUInt32(new[] { (byte)'g', (byte)'e', (byte)'n', (byte)'e' }, 0);
        static readonly uint Gend = BitConverter.ToUInt32(new[] { (byte)'g', (byte)'e', (byte)'n', (byte)'d' }, 0);

        readonly byte[] _d;
        public readonly int Sex, Variant, Stage;
        int _p, _s1, _s2;
        public int SwitchOn = 0xFF;

        public Genome(byte[] data, int sex, int variant, int stage)
        {
            _d = new byte[data.Length + 8];
            Array.Copy(data, _d, data.Length);
            Sex = sex; Variant = variant; Stage = stage;
        }

        public int Position => _p;

        /// <summary>Genome::Reset @00424C40.</summary>
        public void Reset() { _p = 0; SwitchOn = 0xFF; }
        public void Store() => _s1 = _p;
        public void Restore() => _p = _s1;
        public void Store2() => _s2 = _p;
        public void Restore2() => _p = _s2;

        /// <summary>Genome::GetCodon @00424C90.</summary>
        public int Codon(int lo = 0, int hi = 255)
        {
            int v = _d[_p++];
            if (v < lo || v > hi) v = v % (hi - lo + 1) + lo;
            return v;
        }

        /// <summary>Genome::GetToken @00424CC0: 4 bytes, little-endian.</summary>
        public uint Token()
        {
            uint v = BitConverter.ToUInt32(_d, _p);
            _p += 4;
            return v;
        }

        /// <summary>Genome::GetGeneration @00424EA0: the header byte 5 back.</summary>
        public int Generation() => _d[_p - 5];

        uint Word(int p) => BitConverter.ToUInt32(_d, p);

        /// <summary>Genome::GetStart @00424CD0: scan bytewise for "gene" (true, cursor after
        /// it) or "gend" (false).</summary>
        bool GetStart()
        {
            while (true)
            {
                uint w = Word(_p);
                if (w == Gend) return false;
                if (_p >= _d.Length - 8) throw new GenomeInitFailedException("genome without a gend marker");
                _p++;
                if (w == Gene) { _p += 3; return true; }
            }
        }

        /// <summary>Genome::TimeToSwitchOn @00424E40.</summary>
        bool TimeToSwitchOn(int switchOn, int mode) => mode switch
        {
            0 => switchOn == Stage,
            2 => Stage == 0,
            3 => switchOn <= Stage,
            _ => true,
        };

        /// <summary>
        /// Genome::GetGeneType @00424D10: move to the payload of the next expressed gene of
        /// type <paramref name="t"/> and subtype <paramref name="s"/>. False (cursor back where
        /// it was) at an expressed gene of type <paramref name="stopT2"/>, or of type
        /// <paramref name="stopT"/> (and subtype <paramref name="stopS"/> unless -1); false at
        /// the end of the genome.
        /// </summary>
        public bool GetGeneType(int t, int s, int nSub, int mode = 0, int stopT = -1, int stopS = -1, int stopT2 = -1)
        {
            int saved = _p;
            if (!GetStart()) return false;
            while (true)
            {
                int typ = Codon(0, 3);
                int sub = Codon(0, nSub - 1);
                _p += 2;                                   // id, generation
                SwitchOn = Codon(0, 255);
                int flags = Codon(0, 255);
                _p += 1;                                   // mutability
                int variant = Codon(0, 8);
                if (((typ == 3 && sub == 0) || TimeToSwitchOn(SwitchOn, mode))
                    && (flags & 0x20) == 0
                    && ((flags & 0x18) == 0 || ((flags & 8) != 0 && Sex == 1) || ((flags & 0x10) != 0 && Sex == 2))
                    && (variant == 0 || variant == Variant))
                {
                    if (typ == stopT2 || (typ == stopT && (stopS == -1 || stopS == sub)))
                    {
                        _p = saved;
                        return false;
                    }
                    if (typ == t && sub == s) return true;
                }
                if (!GetStart()) return false;
            }
        }

    }
}
