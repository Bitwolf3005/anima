namespace Anima.C2E.Life.Faculties{
    /// <summary>ReproductiveFaculty (ReproductiveFaculty.obj).</summary>
    public sealed class ReproductiveFaculty : IFaculty
    {
        static readonly float FertileOff = 0.314f;          // @005ACDBC
        static readonly float FertileOn = 0.627f;           // @005ACDC0

        public bool Active = true;
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.Services);
        public bool Fertile;                                // +14
        public readonly Locus IAmFertile = new Locus();     // +18, emitter 0
        public readonly Locus IAmPregnant = new Locus();    // +1C, emitter 1
        public readonly Locus BecomeFertile = new Locus();  // +20, receptor 0 / emitter 2
        public readonly Locus ReceptiveToSperm = new Locus();
        public readonly Locus ChanceOfMutation = new Locus(0.5f);
        public readonly Locus DegreeOfMutation = new Locus(0.5f);

        /// <summary>ReproductiveFaculty::Update @004418F0: fertile with hysteresis, then the
        /// two emitters.</summary>
        public void Update(IFacultyServices s)
        {
            float level = BecomeFertile.Value;
            if (Fertile && level < FertileOff) Fertile = false;
            else if (!Fertile && level > FertileOn) Fertile = true;
            IAmFertile.Value = Fertile ? 1f : 0f;
            IAmPregnant.Value = s.IsPregnant() ? 1f : 0f;
        }
    }
}
