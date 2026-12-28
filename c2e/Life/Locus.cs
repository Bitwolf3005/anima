namespace Anima.C2E.Life{
    /// <summary>A float that receptors write and emitters read: an organ value, a reaction
    /// rate, a drive, a faculty input or output (the engine's "float target").</summary>
    public sealed class Locus
    {
        public float Value;

        public Locus(float value = 0f) { Value = value; }
        public override string ToString() => Value.ToString("R");
    }
}
