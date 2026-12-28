using BrainT = Anima.C2E.Life.Brain.Brain;
using BioT = Anima.C2E.Life.Biochemistry.Biochemistry;

namespace Anima.C2E.Life{
    /// <summary>
    /// One faculty update slot of a creature: the nine slots of Creature+D2C, in DS's update order
    /// (<see cref="Creature.Slot"/>). The classic faculties implement it; a replacement takes a slot through a
    /// <see cref="CreatureDesign"/>. The classic faculty objects stay on the creature as its state (their loci are what
    /// the genome wires to), so a replacement update may read and write them, or ignore them.
    /// </summary>
    public interface IFaculty
    {
        /// <summary>The slot runs in <see cref="Creature.OwnUpdate"/> (CAOS can switch it off).</summary>
        bool Active { get; set; }
        /// <summary>One step, as Faculty::Update (vtable +0x1C).</summary>
        void Update(Creature c);
    }
}
