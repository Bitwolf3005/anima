using System;
using System.Text;

namespace Anima.C2E.Life.Genetics{
    /// <summary>
    /// The child's genome from two parents: <c>Genome::Cross</c> @00424460, <c>CrossLoop</c>
    /// @00424660, <c>CopyGene</c> @00424970, <c>CopyCodon</c> @00424B30, <c>NextMarker</c>
    /// @004248D0, <c>FindGene</c> @00424930, <c>Terminate</c> @00424880. Read from the
    /// disassembly.
    ///
    /// The genome bytes are as the engine holds them: no "dna3" header, the first gene at 0,
    /// ending with "gend". Gene header: "gene", type +4, subtype +5, id +6, generation +7,
    /// switch-on +8, flags +9 (1 mutable, 2 can duplicate, 4 can be cut), mutability +10.
    ///
    /// Engine quirks kept:
    /// - The mutation rates used for every gene are those of the parent the crossover starts
    ///   from (a flag set once at the start), not of the parent being copied; a duplicated
    ///   gene uses the other parent's.
    /// - The callers (<c>ReproductiveFaculty::AcceptSperm</c>, <c>DonateSperm</c>) pass the
    ///   chance and degree loci through <c>__ftol</c> unscaled, so with loci in 0..1 they are
    ///   0 (1 only at exactly 1.0); only each gene's mutability byte matters.
    /// - A duplication bumps the generation byte in the parent's buffer, not just the copy.
    /// - The parents' monikers are written at bytes 13 and 45 whatever the first gene is.
    /// </summary>
    public static class Crossover
    {
        const uint Gene = 0x656E6567, Gend = 0x646E6567;    // "gene", "gend"
        const float Inv65535 = 1.5259021893143654e-05f;    // @005AC094
        const double DegreeScale = 0.4980392156862745;      // @005AC950 (127/255)

        sealed class Buf
        {
            public byte[] D;
            public int P;
            public Buf(byte[] d) { D = d; }
            public uint Int(int at) => BitConverter.ToUInt32(D, at);
            public uint Here => Int(P);
            /// <summary>Genome::GeneID @00424910.</summary>
            public int GeneId => D[P + 4] << 16 | D[P + 5] << 8 | D[P + 6];

            /// <summary>Genome::NextMarker @004248D0: scan byte by byte for "gene" (true,
            /// left on it) or "gend" (false).</summary>
            public bool NextMarker()
            {
                P++;
                uint v = Int(P);
                P++;
                while (true)
                {
                    if (v == Gend) return false;
                    if (v == Gene) break;
                    v = Int(P);
                    P++;
                }
                P--;
                return true;
            }

            /// <summary>Genome::FindGene @00424930: from the start, the first gene with the id.</summary>
            public bool FindGene(int id)
            {
                P = 0;
                int g = GeneId;
                while (true)
                {
                    if (id == g) return true;
                    if (!NextMarker()) return false;
                    g = GeneId;
                }
            }
        }

        static Buf Copy(byte[] src)
        {
            // padded: NextMarker and the "gend" tests read 4 bytes at any offset
            var d = new byte[src.Length + 8];
            Array.Copy(src, d, src.Length);
            return new Buf(d);
        }

        /// <summary>Genome::Cross @00424460 with CrossLoop. <paramref name="mumChance"/> ..
        /// <paramref name="dadDegree"/> are the byte arguments as the engine passes them
        /// (see the class notes).</summary>
        public static CrossResult Cross(byte[] mum, byte[] dad, string mumMoniker, string dadMoniker,
            int mumChance, int mumDegree, int dadChance, int dadDegree, EngineState g)
        {
            var m = Copy(mum);
            var d = Copy(dad);
            int total = mum.Length + dad.Length;
            var child = new Buf(new byte[total + 0x800 + 8]);
            var res = new CrossResult();
            int lastId = -1;   // the engine leaves the buffer address here; a run always sets it

            Buf src, other;
            bool fromMum = ((g.Next() >> 17) << 1 & 0xFFFF8000u) != 0;
            if (fromMum) { src = m; other = d; } else { src = d; other = m; }
            int chance = fromMum ? mumChance : dadChance, degree = fromMum ? mumDegree : dadDegree;
            int chance2 = fromMum ? dadChance : mumChance, degree2 = fromMum ? dadDegree : mumDegree;

            bool Done() => child.P >= total || src.Here == Gend;

            while (true)
            {
                // a run of 10..100 genes from the current parent
                int count = (int)((g.Next() >> 17) * 0x5B) >> 15;
                count += 10;
                for (int i = 0; i < count; i++)
                {
                    if (Done()) goto end;
                    lastId = src.GeneId;
                    CopyGene(child, src, chance, degree, g, res);
                }
                if (Done()) goto end;
                int id = src.GeneId;
                if (!other.FindGene(id) || src.GeneId == lastId) continue;

                // cross over to the other parent at the same gene
                res.Crossovers++;
                var old = src; src = other; other = old;
                if (g.Quirks.Fixed(Quirk.CrossStartParentRates))
                {   // fixed: the rates follow the parent being copied
                    (chance, chance2) = (chance2, chance);
                    (degree, degree2) = (degree2, degree);
                }
                if (((g.Next() >> 17) * 0x51 & 0xFFFF8000u) != 0) continue;
                int k = ((int)((g.Next() >> 17) << 1) >> 15) + 1;
                if (k == 1)
                {
                    // duplicate: the old parent's copy of the gene as well
                    if ((old.D[old.P + 9] & 2) == 0) continue;
                    old.D[old.P + 7]++;
                    res.Duplications++;
                    CopyGene(child, old, chance2, degree2, g, res);
                }
                else if (k == 2)
                {
                    // cut: skip the gene in the new parent
                    if ((src.D[src.P + 9] & 4) == 0) continue;
                    res.Cuts++;
                    if (!src.NextMarker()) goto end;
                }
            }
        end:
            // Genome::Terminate
            BitConverter.GetBytes(Gend).CopyTo(child.D, child.P);
            child.P += 4;

            // Cross: the parents' monikers into the first gene, 32 bytes each, zero padded
            WriteMoniker(child.D, 13, mumMoniker);
            WriteMoniker(child.D, 45, dadMoniker);

            res.Child = new byte[child.P];
            Array.Copy(child.D, res.Child, child.P);
            return res;
        }

        static void WriteMoniker(byte[] d, int at, string moniker)
        {
            byte[] s = Encoding.ASCII.GetBytes(moniker ?? "");
            for (int i = 0; i < 32; i++) d[at + i] = i < s.Length ? s[i] : (byte)0;
        }

        /// <summary>Genome::CopyGene @00424970: the 8 bytes up to the generation as they are,
        /// switch-on through CopyCodon, the flags as they are, the rest through CopyCodon.</summary>
        static void CopyGene(Buf dst, Buf src, int chance, int degree, EngineState g, CrossResult res)
        {
            int mutW = src.D[src.P + 10];
            bool mutable = (src.D[src.P + 9] & 1) != 0;
            for (int i = 0; i < 8; i++) dst.D[dst.P++] = src.D[src.P++];
            CopyCodon(dst, src, mutable, mutW, chance, degree, g, res);
            dst.D[dst.P++] = src.D[src.P++];
            int n = 9;
            uint v = src.Here;
            if (v != Gene)
            {
                do
                {
                    if (v == Gend) break;
                    n++;
                    CopyCodon(dst, src, mutable, mutW, chance, degree, g, res);
                    v = src.Here;
                } while (v != Gene);
                if (n > 0x3FF) throw new GenomeInitFailedException("Genome::CopyGene: genome too long gene");
            }
        }

        /// <summary>Genome::CopyCodon @00424B30.</summary>
        static void CopyCodon(Buf dst, Buf src, bool mutable, int mutW, int chance, int degree,
            EngineState g, CrossResult res)
        {
            byte b = src.D[src.P++];
            if (mutable)
            {
                uint r = g.Next() >> 17;
                int a = (0x100 - mutW) * 0x12C0;
                a = (a + (int)((uint)(a >> 31) & 0xFF)) >> 8;
                a *= 0x100 - chance;
                a = (a + (int)((uint)(a >> 31) & 0xFF)) >> 8;
                if (unchecked((uint)(a + 1) * r & 0xFFFF8000u) == 0)
                {
                    uint x15 = g.Next() >> 17;
                    int v = unchecked((int)(x15 * 0x10001u)) >> 15;
                    double x = v * (double)Inv65535;
                    double y = (0xFF - degree) * DegreeScale + 1.0;
                    byte bit = (byte)Fp.Ftol(Math.Pow(x, y) * 255.0);
                    if (bit == 0) bit = 1;
                    byte nb = (byte)(bit ^ b);
                    if (nb != b) res.Mutations++;
                    b = nb;
                }
            }
            dst.D[dst.P++] = b;
        }
    }
}
