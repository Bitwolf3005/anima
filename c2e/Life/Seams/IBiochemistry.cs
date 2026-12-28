using Anima.C2E.Life.Genetics;

namespace Anima.C2E.Life{
    /// <summary>
    /// The biochemistry as the creature and its other faculties see it. The classic
    /// <see cref="Anima.C2E.Life.Biochemistry.Biochemistry"/> is the default; a <see cref="CreatureDesign"/> gives a creature another one.
    /// Tools that need organs, reactions or decay rates (saves, save export, the inspector) use
    /// <see cref="Creature.ClassicBiochemistry"/> and don't work with another biochemistry.
    /// </summary>
    public interface IBiochemistry
    {
        /// <summary>The faculty runs in <see cref="Creature.OwnUpdate"/> (CAOS can switch it off).</summary>
        bool Active { get; set; }
        /// <summary>The 256 chemical concentrations (the brain shares this array).</summary>
        float[] Concentrations { get; }

        /// <summary>One expression pass of the biochemistry genes; <paramref name="resolve"/> finds the creature's loci.</summary>
        void ReadFromGenome(Genome g, LocusResolver resolve, Locus invalid);
        /// <summary>One biochemistry step (every fourth world tick).</summary>
        void Update();

        /// <summary>Set a chemical, clamped to [0, 1].</summary>
        void SetChemical(int chemical, float value);
        /// <summary>Add to a chemical, clamped to [0, 1]; chemical 0 is ignored.</summary>
        void AddChemical(int chemical, float amount);
    }
}
