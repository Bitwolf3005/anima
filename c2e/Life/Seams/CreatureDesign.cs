using BrainT = Anima.C2E.Life.Brain.Brain;
using BioT = Anima.C2E.Life.Biochemistry.Biochemistry;

namespace Anima.C2E.Life{
    /// <summary>
    /// Builds a creature's swappable parts: its brain, its biochemistry and the nine update slots. The
    /// default, <see cref="Classic"/>, is DS's. Subclass it and override what you replace; hand it to the
    /// <see cref="Creature"/> constructor, or set the world's design so every new creature gets it.
    /// A saved creature always loads classic (saves hold the classic brain and biochemistry).
    /// </summary>
    public class CreatureDesign
    {
        public static readonly CreatureDesign Classic = new CreatureDesign();

        public virtual IBrain NewBrain() => new BrainT();
        public virtual IBiochemistry NewBiochemistry() => new BioT();

        /// <summary>The nine slots for a new creature, in update order (<see cref="Creature.Slot"/>). The default is the
        /// creature's own faculties; called once in the constructor, after the brain and biochemistry exist and before
        /// the first expression.</summary>
        public virtual IFaculty[] Faculties(Creature c) => c.ClassicFaculties();
    }
}
