using System;

namespace Anima.C2E.Life.Brain{
    /// <summary>Tract::ReinforcementDetails: reward or punishment through a chemical.</summary>
    public sealed class ReinforcementDetails
    {
        public bool Enabled;
        public float Threshold, Rate;
        public byte Chemical;

        /// <summary>ReinforceAVariable @0040C320 on weight 0.</summary>
        public void Reinforce(double level, float[] weights)
        {
            if (Threshold < level)
                weights[0] = (float)Fp.Clamp1((level - Threshold) * Rate + weights[0]);
        }
    }
}
