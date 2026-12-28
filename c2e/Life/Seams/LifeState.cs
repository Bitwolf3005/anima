using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Life{
    /// <summary>A creature's state of life, as LifeFaculty keeps it (ZOMB, UNCS, DEAD and the sleep commands read it).</summary>
    public enum LifeState
    {
        Zombie = 0, Alive = 1, Asleep = 2, Dreaming = 3, Unconscious = 4, Dead = 5,
    }
}
