namespace Anima.C2E.Life.Faculties{
    /// <summary>ExpressiveFaculty: blinking and the facial expression.</summary>
    public sealed class ExpressiveFaculty : IFaculty
    {
        public const int Expressions = 6, Drives = 20, Sleepiness = 7;

        public bool Active = true;
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.State, c.Life, c.Engine);
        /// <summary>+14: 6 expressions x 20 drive weights.</summary>
        public readonly float[,] DriveWeights = new float[Expressions, Drives];
        /// <summary>+1F4: 6 expression weights.</summary>
        public readonly float[] Weights = new float[Expressions];

        /// <summary>ExpressiveFaculty::Update @00435F70.</summary>
        public void Update(CreatureState c, LifeFaculty life, EngineState g)
        {
            // FMUL by 16.0, FSTP to a float, FISTP (round to nearest even)
            int x = Fp.Fist((float)(c.Drives[Sleepiness].Value * 16.0));
            int eyes = 0;
            if (life.State == LifeState.Alive || life.State == LifeState.Zombie)
            {
                uint r = (uint)g.Next15();
                eyes = (unchecked(r * (uint)(18 - x)) & 0xFFFF8000u) != 0 ? 1 : 0;
            }
            c.EyeState = eyes;
            int want = ExpressionFromDrives(c);
            int have = c.FacialExpression;
            // a face goes back to neutral before changing
            if (want != have) c.FacialExpression = (byte)(have != 0 ? 0 : want);
        }

        /// <summary>ExpressiveFaculty::CalculateExpressionFromDrives @00436030.</summary>
        public int ExpressionFromDrives(CreatureState c)
        {
            int best = 0;
            double bestScore = 0.1f;
            for (int e = 0; e < Expressions; e++)
            {
                double acc = 0.0;
                for (int k = 0; k < Drives; k++)
                {
                    double w = DriveWeights[e, k];
                    double d = c.Drives[k].Value;
                    acc = w < 0.0 ? (float)(acc - (1.0 - d) * w) : (float)(d * w + acc);
                }
                double score = acc * Weights[e];
                if (bestScore < score) { best = e; bestScore = (float)score; }
            }
            return best;
        }
    }
}
