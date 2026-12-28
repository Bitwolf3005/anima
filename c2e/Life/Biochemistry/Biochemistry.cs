using System.Collections.Generic;

namespace Anima.C2E.Life.Biochemistry{
    /// <summary>
    /// The biochemistry faculty: 256 chemicals with decay rates, neuroemitters and organs
    /// (Biochemistry.obj, Organ.obj). <see cref="Update"/> is Biochemistry::Update @0040D280.
    /// </summary>
    public sealed class Biochemistry : IBiochemistry
    {
        bool IBiochemistry.Active { get => Active; set => Active = value; }
        float[] IBiochemistry.Concentrations => Concentrations;

        /// <summary>Biochemistry::ReadFromGenome @0040CD00 (in <see cref="Genetics.Expression.ReadBiochemistry"/>).</summary>
        public void ReadFromGenome(Genetics.Genome g, Genetics.LocusResolver resolve, Locus invalid) =>
            Genetics.Expression.ReadBiochemistry(this, g, resolve, invalid);

        public const int Atp = 35, Adp = 36, Injury = 127;

        /// <summary>Organ::myRateOfDecay (life force decay per biotick).</summary>
        public static readonly float RateOfDecay = Fp.FromBits(0x3727C5AC);
        /// <summary>Organ::myMinLifeForce: an organ with less long-term life force is dead.</summary>
        public const float MinLifeForce = 0.5f;

        /// <summary>The world's quirk switches (the creature sets them from its EngineState).</summary>
        public Quirks Quirks = new Quirks();

        public readonly float[] Concentrations = new float[256];
        public readonly float[] DecayRates = new float[256];
        public readonly List<NeuroEmitter> NeuroEmitters = new List<NeuroEmitter>();
        public readonly List<Organ> Organs = new List<Organ>();
        /// <summary>+14: the last organ gene's energy cost times its clock rate (written by
        /// expression; nothing reads it).</summary>
        public float X14;
        public bool Active = true;

        public float GetChemical(int c) => Concentrations[c];

        /// <summary>Biochemistry::SetChemical @0040C880 (the sensory faculty's smells): set,
        /// clamped to [0, 1]; NaN fails both x87 compares the "&lt; 0" way and becomes 0.</summary>
        public void SetChemical(int c, float v) => Concentrations[c] = v > 1f ? 1f : !(v >= 0f) ? 0f : v;

        void StoreClamped(int c, double v)
        {
            if (v > 1.0) Concentrations[c] = 1f;
            else if (v < 0.0 || double.IsNaN(v)) Concentrations[c] = 0f;   // FCOM C0: less or unordered
            else Concentrations[c] = (float)v;
        }

        /// <summary>Biochemistry::AddChemical @0040C8E0: clamp to [0, 1]; chemical 0 is
        /// ignored. <paramref name="amount"/> is the float argument.</summary>
        public void AddChemical(int c, float amount)
        {
            if (c != 0) StoreClamped(c, (double)amount + Concentrations[c]);
        }

        /// <summary>Biochemistry::SubChemical @0040C940.</summary>
        public void SubChemical(int c, float amount)
        {
            if (c != 0) StoreClamped(c, (double)Concentrations[c] - amount);
        }

        /// <summary>Biochemistry::Update @0040D280: neuroemitters, every organ, then every
        /// chemical decays.</summary>
        public void Update()
        {
            foreach (NeuroEmitter e in NeuroEmitters)
            {
                double s = (double)e.SampleRate + e.Accumulator;
                e.Accumulator = (float)s;
                if (s > 1.0)
                {
                    e.Accumulator = (float)((double)e.Accumulator - 1.0);
                    double p = 1.0;
                    for (int j = 0; j < 3; j++) p = p * e.Inputs[j].Value;
                    double pStored = (float)p;                 // FST to a local; ST0 keeps p
                    for (int j = 0; j < 4; j++)
                        AddChemical(e.Outputs[j].Chemical,
                                    (float)((j == 0 ? p : pStored) * e.Outputs[j].Amount));
                }
            }
            foreach (Organ o in Organs) o.Update(this);
            for (int c = 0; c < 256; c++)
                Concentrations[c] = (float)((double)DecayRates[c] * Concentrations[c]);
        }
    }
}
