namespace Anima.C2E.Life.Faculties{
    /// <summary>
    /// The creature's own fields that its faculties share (in the engine they live on the
    /// Creature and SkeletalCreature objects and are reached through the
    /// AgentFacultyInterface at Creature+CD0).
    /// </summary>
    public sealed class CreatureState
    {
        /// <summary>The 20 drive levels (Creature+D50; loci "drive levels" 0-19).</summary>
        public readonly Locus[] Drives = NewLoci(20);

        /// <summary>This creature's agent handle.</summary>
        public long Self;
        /// <summary>The classifier its scripts are found by (family 4 for creatures).</summary>
        public byte Family = 4, Genus;
        public ushort Species;

        /// <summary>The agent the creature is attending to ("it"), Creature+CF8.</summary>
        public long It;
        /// <summary>Creature+CFC: the current action needs no "it".</summary>
        public bool Introspective;
        /// <summary>Where to press "it" (Creature::TrackIt), Creature+D00.</summary>
        public Vec2 ItPosition;

        /// <summary>SkeletalCreature: facial expression (0 normal .. 5 sleepy) and eye
        /// state (1 open).</summary>
        public byte FacialExpression;
        public int EyeState;
        /// <summary>The current animation string; ResetAnimationString empties it.</summary>
        public string Animation = "";

        public string Moniker = "", MotherMoniker = "", FatherMoniker = "";

        // creature loci (Creature::GetLocusAddress)
        public readonly Locus PermanentlyActive = new Locus(1f);     // Creature+DA0
        public readonly Locus[] Floating = NewLoci(32);              // Creature+DA4
        public readonly Locus AirQuality = new Locus(1f);            // Creature+E24 (SetupDefaults @00419510: 1.0)
        public readonly Locus Crowdedness = new Locus();             // Creature+E28
        /// <summary>Every locus the engine has no float for (Creature+E2C).</summary>
        public readonly Locus Invalid = new Locus();
        // SkeletalCreature loci
        public readonly Locus MuscleEnergyUsed = new Locus();
        public readonly Locus SlopeUp = new Locus(), SlopeDown = new Locus();
        public readonly Locus[] Gaits = NewLoci(16);

        internal static Locus[] NewLoci(int n)
        {
            var a = new Locus[n];
            for (int i = 0; i < n; i++) a[i] = new Locus();
            return a;
        }
    }
}
