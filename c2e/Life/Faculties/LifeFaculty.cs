namespace Anima.C2E.Life.Faculties{
    /// <summary>LifeFaculty: age, life stage, sleep and death (LifeFaculty.obj).</summary>
    public sealed class LifeFaculty : IFaculty
    {
        public bool Active = true;
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.Services);
        public readonly Locus Asleep = new Locus();                     // +14, emitter sensorimotor 1
        public readonly Locus Die = new Locus();                        // +18, receptor immune 0
        public readonly Locus[] Ageing = CreatureState.NewLoci(7);      // +1C, somatic 0-6
        public bool Born;                                               // +38
        public LifeState State = LifeState.Alive;                       // +3C
        public int NextStage = 1;                                       // +40
        public int Sex;                                                 // +44: 1 male, 2 female
        public int Stage;                                               // +48
        public int Variant;                                             // +4C
        public int Age;                                                 // +50, in ticks
        public int Pending;                                             // +54

        /// <summary>LifeFaculty::Update @004366F0.</summary>
        public void Update(IFacultyServices s)
        {
            if (Born && State != LifeState.Dead) Age += 4;
            Asleep.Value = State == LifeState.Asleep ? 1f : 0f;
            if (Pending != 0)
            {
                // an earlier ForceAgeing found the next stage's body parts still loading
                if (!s.PrepareForAgeing(NextStage)) return;
                Stage++;
                s.ReadFromGenome();
                NextStage++;
                Pending--;
                s.SendAgeEvent();
                if (Stage >= 7)
                {
                    s.SetWhetherDead(true);
                    if (Stage > 6) s.SetWhetherDead(true);   // the engine asks twice
                }
            }
            else if (Stage > 6) s.SetWhetherDead(true);
            if (Stage < 7 && Ageing[Stage].Value != 0f) ForceAgeing(s);
            if (Die.Value > 0f) s.SetWhetherDead(true);
        }

        /// <summary>LifeFaculty::SetWhetherZombie @00436A80 (CAOS ZOMB): not when dead; zombie, or back to
        /// alive only from zombie (SetState(!on)).</summary>
        public void SetWhetherZombie(bool on)
        {
            if (State != LifeState.Dead && (on || State == LifeState.Zombie))
                State = on ? LifeState.Zombie : LifeState.Alive;
        }

        /// <summary>LifeFaculty::ForceAgeing @004367B0 (also CAOS AGES).</summary>
        public void ForceAgeing(IFacultyServices s)
        {
            if (Stage < 7)
            {
                if (s.PrepareForAgeing(NextStage))
                {
                    Stage++;
                    s.ReadFromGenome();
                    NextStage++;
                    s.SendAgeEvent();
                }
                else Pending++;
                if (Stage < 7) return;
            }
            s.SetWhetherDead(true);
        }
    }
}
