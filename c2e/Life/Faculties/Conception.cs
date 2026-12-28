using System;
using System.Collections.Generic;
using System.Text;
using Anima.C2E.Life.Brain;
using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Life.Faculties{
    /// <summary>
    /// Conception: <c>ReproductiveFaculty::DonateSperm</c> @004419C0 (the father, CAOS MATE) and
    /// <c>AcceptSperm</c> @00441AC0 (the mother), with <c>GenomeStore::CrossoverFrom</c>
    /// @00426010, <c>IdenticalTwinFrom</c> @004263C0 and <c>GenerateUniqueMoniker</c> @00427300
    /// (<c>TryGenerateUniqueMoniker</c> @00544580, <c>GenerateUniqueIdentifier</c> @00543CE0).
    /// Ported from the decompile and disassembly of those functions.
    ///
    /// Every random draw is the engine's, in its order. What the core cannot reproduce is
    /// left to the host: the moniker's last part (an MD5 of time stamps, the mouse, a UUID and
    /// the random bytes drawn here), whether a genome file exists, writing it, and the
    /// history store (the events are <see cref="History.RegisterConception"/>).
    ///
    /// Engine quirks kept:
    /// - Both partners' mutation loci go through <c>__ftol</c> unscaled (0..1 -> 0 unless
    ///   exactly 1), so a mating crosses with chance and degree 0 (see <see cref="Crossover"/>).
    /// - The father's fertility is cleared after every donation, conception or not.
    /// - The "subsequent" chance is only read when the maximum is above 2; a first-chance
    ///   success with a maximum of 1 is clamped back to one child.
    /// - The identical-twin roll is drawn even for a single child; twins copy slot 1.
    /// - The moniker generator draws its loop bound again on every round.
    /// </summary>
    public static class Conception
    {
        public const string MaximumVar = "engine_multiple_birth_maximum";
        public const string FirstChanceVar = "engine_multiple_birth_first_chance";
        public const string SubsequentChanceVar = "engine_multiple_birth_subsequent_chance";
        public const string IdenticalChanceVar = "engine_multiple_birth_identical_chance";

        /// <summary>(float)(x * 0x10001 &gt;&gt; 15) * (1/65535) &lt; p, at x87 precision.</summary>
        static bool Roll(EngineState g, double p) => g.NextSigned() * (double)SVRule.RandScale < p;

        /// <summary>One partner as conception sees it: the reproductive faculty, the slot-0
        /// genome (.gen bytes) and moniker, and the slots 1..n.</summary>
        public sealed class Parent
        {
            public Creature? Creature;
            public ReproductiveFaculty Reproductive = new ReproductiveFaculty();
            public byte[] Genome = Array.Empty<byte>();
            public string Moniker = "";
            public List<ChildSlot> Children = new List<ChildSlot>();
            /// <summary>ReproductiveFaculty::IsPregnant @00441960: slot 1 holds a moniker.</summary>
            public bool IsPregnant => Children.Count > 0 && Children[0].Moniker.Length != 0;

            public static Parent Of(Creature c) => new Parent
            {
                Creature = c, Reproductive = c.Reproductive, Genome = c.GenomeData,
                Moniker = c.State.Moniker, Children = c.Children,
            };
        }

        /// <summary>DonateSperm @004419C0 on the father: if "it" is a female (species 2) of
        /// his own family and genus, she accepts his sperm; his fertility is then cleared.</summary>
        public static void DonateSperm(Creature dad)
        {
            long it = dad.State.It;
            ICreatureHost h = dad.Host;
            if (it == 0 || h.IsGarbage(it)) return;                 // AgentHandle::IsValid
            if (h.GetFamily(it) != dad.State.Family || h.GetGenus(it) != dad.State.Genus
                || h.GetSpecies(it) != 2) return;                    // Classifier::operator==
            ReproductiveFaculty r = dad.Reproductive;
            int chance = MutationByte(r.ChanceOfMutation.Value, dad.Engine);  // +0x28
            int degree = MutationByte(r.DegreeOfMutation.Value, dad.Engine);  // +0x2C
            Creature? mum = h.GetCreature(it);
            if (mum != null) AcceptSperm(Parent.Of(mum), Parent.Of(dad), chance, degree, h, mum.Engine);
            r.Fertile = false;
        }

        /// <summary>A mutation locus (0..1) as the byte Cross takes. The engine passes it
        /// through __ftol unscaled, so it is 0 (1 only at exactly 1.0); fixed, it is scaled to 0..255.</summary>
        public static int MutationByte(float v, EngineState g) =>
            (g.Quirks.Fixed(Quirk.MateMutationUnscaled) ? Fp.Ftol(v * 255f) : Fp.Ftol(v)) & 0xFF;

        /// <summary>AcceptSperm @00441AC0 on the mother.</summary>
        public static void AcceptSperm(Parent mum, Parent dad, int dadChance, int dadDegree,
            ICreatureHost h, EngineState g)
        {
            ReproductiveFaculty r = mum.Reproductive;
            if (!r.Fertile || !dad.Reproductive.Fertile || mum.IsPregnant) return;
            if (!Roll(g, r.ReceptiveToSperm.Value)) return;

            int max = h.GetGameVarInteger(MaximumVar);
            if (max < 1) max = 1;
            int count = 1;
            if (Roll(g, h.GetGameVarFloat(FirstChanceVar)))
            {
                count = 2;
                if (max > 2)
                    while (Roll(g, h.GetGameVarFloat(SubsequentChanceVar)) && ++count < max) { }
            }
            if (count > max) count = max;
            bool identical = Roll(g, h.GetGameVarFloat(IdenticalChanceVar));

            int mumChance = MutationByte(r.ChanceOfMutation.Value, g);
            int mumDegree = MutationByte(r.DegreeOfMutation.Value, g);
            for (int i = 0; i < count; i++)
            {
                if (i == 0 || !identical)
                    CrossoverFrom(mum, i + 1, dad, mumChance, mumDegree, dadChance, dadDegree, h, g);
                else
                    IdenticalTwinFrom(mum, i + 1, dad, h, g);
            }
        }

        /// <summary>GenomeStore::CrossoverFrom @00426010: cross the parents' slot-0 genomes
        /// into the mother's slot <paramref name="slot"/>. False if either has no moniker.</summary>
        public static bool CrossoverFrom(Parent mum, int slot, Parent dad,
            int mumChance, int mumDegree, int dadChance, int dadDegree, ICreatureHost h, EngineState g)
        {
            var child = CrossGenomes(mum.Moniker, mum.Genome, dad.Moniker, dad.Genome,
                mumChance, mumDegree, dadChance, dadDegree, h, g);
            if (child == null) return false;
            FillSlot(mum, slot, child.Moniker, child.Genome!);
            h.Conceived(mum.Creature, slot, child.Moniker, child.Genome!, mum.Moniker, dad.Moniker, false);
            return true;
        }

        /// <summary>The part of GenomeStore::CrossoverFrom @00426010 before FillSlot: cross two genomes, make the
        /// child's moniker and register its conception event. Null if either moniker is empty.</summary>
        public static ChildSlot? CrossGenomes(string mumMon, byte[] mumGenome, string dadMon, byte[] dadGenome,
            int mumChance, int mumDegree, int dadChance, int dadDegree, ICreatureHost h, EngineState g,
            LifeEventType type = LifeEventType.Conceived)
        {
            if (mumMon.Length == 0 || dadMon.Length == 0) return null;
            CrossResult x = Crossover.Cross(Strip(mumGenome), Strip(dadGenome), mumMon, dadMon,
                mumChance, mumDegree, dadChance, dadDegree, g);
            string moniker = GenerateUniqueMoniker(mumMon, dadMon, x.Child[12], h, g);
            byte[] gen = WithHeader(x.Child);
            History.RegisterConception(h, moniker, x.Child[12], x.Mutations, x.Crossovers,
                mumMon, dadMon, type);
            return new ChildSlot { Moniker = moniker, Genome = gen };
        }

        /// <summary>GenomeStore::IdenticalTwinFrom @004263C0: slot 1's genome again, under a
        /// new moniker drawn from the parents' own monikers (AcceptSperm passes both stores,
        /// slot 0). The genome is read back from its file, so the history gets 0 mutations and
        /// 0 crossovers.</summary>
        public static bool IdenticalTwinFrom(Parent mum, int slot, Parent dad, ICreatureHost h, EngineState g)
        {
            if (mum.Children.Count == 0 || mum.Children[0].Genome is not byte[] src) return false;
            string mumMon = mum.Moniker, dadMon = dad.Moniker;
            if (mumMon.Length == 0 || dadMon.Length == 0) return false;
            string moniker = GenerateUniqueMoniker(mumMon, dadMon, src[16], h, g);
            byte[] gen = (byte[])src.Clone();
            FillSlot(mum, slot, moniker, gen);
            h.Conceived(mum.Creature, slot, moniker, gen, mumMon, dadMon, true);
            History.RegisterConception(h, moniker, src[16], 0, 0, mumMon, dadMon, LifeEventType.Conceived);
            return true;
        }

        /// <summary>GenomeStore::FillSlot @00426910: slots 1..n are <see cref="Parent.Children"/>.</summary>
        static void FillSlot(Parent c, int slot, string moniker, byte[] genome)
        {
            while (c.Children.Count < slot) c.Children.Add(new ChildSlot());
            c.Children[slot - 1].Moniker = moniker;
            c.Children[slot - 1].Genome = genome;
        }

        /// <summary>A stand-in for the moniker's unique part, not the engine's (that hashes time stamps and a UUID):
        /// FNV-1a over the inputs, 4 groups of 5 letters as the engine spells them (value % 31, then >> 5).</summary>
        public static string StandInUniqueIdentifier(string mumMoniker, string dadMoniker, byte[] randomBytes)
        {
            const string abc = "abcdefghjklmnpqrstuvwxyz23456789";
            uint h = 2166136261;
            void Mix(byte b) { h = unchecked((h ^ b) * 16777619); }
            foreach (char ch in mumMoniker + "|" + dadMoniker) Mix((byte)ch);
            foreach (byte b in randomBytes) Mix(b);
            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < 4; k++)
            {
                if (k > 0) sb.Append('-');
                Mix((byte)k);
                uint v = h;
                for (int j = 0; j < 5; j++) { sb.Append(abc[(int)(v % 31)]); v >>= 5; }
            }
            return sb.ToString();
        }

        /// <summary>GenerateUniqueMoniker @00427300: try again while a genome file of that
        /// name exists. "GGG-name-uid": the generation is one more than the older parent's
        /// (the mother's own with no father), the name is a friendly name for the genus.</summary>
        public static string GenerateUniqueMoniker(string mum, string dad, int genus, ICreatureHost h, EngineState g)
        {
            string m;
            do m = TryGenerateUniqueMoniker(mum, dad, genus, h, g);
            while (h.GenomeFileExists(m));
            return m;
        }

        /// <summary>TryGenerateUniqueMoniker @00544580.</summary>
        public static string TryGenerateUniqueMoniker(string mum, string dad, int genus, ICreatureHost h, EngineState g)
        {
            // "Moniker Friendly Names <genus + 1>", else "Moniker Friendly Names"
            string[] names = h.GetMonikerFriendlyNames(genus);
            uint x = g.Next() >> 17;
            int index = unchecked((int)(x * (uint)names.Length)) >> 15;
            string n = names.Length > 0 ? names[index] : "";
            string name = n + n + n + n + "xxxx";
            name = name.Substring(0, 4);

            int gm = LeadingInt(mum), gd = LeadingInt(dad);
            int gen = Math.Max(gm, gd) + 1;
            if (mum.Length != 0 && dad.Length == 0) gen = gm;

            string uid = h.GenerateUniqueIdentifier(mum, dad, UniqueIdentifierBytes(g));
            return gen.ToString("D3") + "-" + name + "-" + uid;
        }

        /// <summary>The random part of GenerateUniqueIdentifier @00543CE0: one draw for the
        /// first bound, then per round a byte ((x &lt;&lt; 8) &gt;&gt; 15) and a new bound
        /// ((x * 101) &gt;&gt; 15) + 200; it stops once the round count reaches the bound.</summary>
        public static byte[] UniqueIdentifierBytes(EngineState g)
        {
            var bytes = new List<byte>(300);
            int bound = Bound(g);
            int i = 0;
            if (bound > 0)
                do
                {
                    bytes.Add((byte)((int)((g.Next() >> 17) << 8) >> 15));
                    i++;
                } while (i < Bound(g));
            return bytes.ToArray();

            static int Bound(EngineState g) => ((int)((g.Next() >> 17) * 101) >> 15) + 200;
        }

        /// <summary>istream &gt;&gt; int on the moniker: the leading decimal digits, else 0.</summary>
        static int LeadingInt(string s)
        {
            int i = 0, v = 0;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            int start = i;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') { v = v * 10 + (s[i] - '0'); i++; }
            return i > start ? v : 0;
        }

        static byte[] Strip(byte[] gen)
        {
            if (gen.Length >= 4 && gen[0] == 'd' && gen[1] == 'n' && gen[2] == 'a' && gen[3] == '3')
                return gen.AsSpan(4).ToArray();
            return gen;
        }

        static byte[] WithHeader(byte[] genes)
        {
            var d = new byte[genes.Length + 4];
            Encoding.ASCII.GetBytes("dna3").CopyTo(d, 0);
            genes.CopyTo(d, 4);
            return d;
        }

    }
}
