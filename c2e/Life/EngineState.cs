namespace Anima.C2E.Life{
    /// <summary>
    /// Engine globals that every creature in a world shares: the random number generator
    /// (RandQD1::idum @0062D858) and SVRule::invalidVariables @0060D6EC (8 floats a lobe's
    /// "input neuron" and "dendrite" operands point at). To reproduce the original engine
    /// tick for tick, a host must give all creatures in one world the same instance, and use
    /// it for its own random draws in the same order the engine does.
    /// </summary>
    public sealed class EngineState
    {
        /// <summary>RandQD1::idum.</summary>
        public uint Idum;

        /// <summary>SVRule::invalidVariables.</summary>
        public readonly float[] InvalidVariables = new float[8];

        /// <summary>The catalogue's speech data (words, baby words, infant speech, the actions
        /// a new friend primes): world-wide, as the engine's catalogue is.</summary>
        public Faculties.SpeechCatalogue Speech = Faculties.SpeechCatalogue.English;

        /// <summary>Which engine bugs are fixed (none by default = the original engine).</summary>
        public readonly Quirks Quirks = new Quirks();

        public EngineState(uint idum = 0) { Idum = idum; }

        /// <summary>Advance the generator: idum = idum * 1664525 + 1013904223. Callers mostly
        /// use the top 15 bits (idum &gt;&gt; 17).</summary>
        public uint Next()
        {
            unchecked { Idum = Idum * 0x19660Du + 0x3C6EF35Fu; }
            return Idum;
        }

        /// <summary>The top 15 bits of the next value (0..32767).</summary>
        public int Next15() => (int)(Next() >> 17);

        /// <summary>The value the SVRule "random" operand and opcode 41 scale: (x * 0x10001)
        /// as a signed int, arithmetic shift right 15, with x the top 15 bits.</summary>
        public int NextSigned()
        {
            uint x = Next() >> 17;
            int v = unchecked((int)(x * 0x10001u));
            return v >> 15;
        }
    }
}
