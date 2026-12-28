namespace Anima.C2E.World;

/// <summary>What an agent is (<see cref="C2EWorld.KindFor"/>, by classifier). A <see cref="Kind.Fruit"/> is any
/// crop (2 3, 2 8, 2 11: the eaten counts); Emitter is everything else. The values are the world file's.</summary>
public enum Kind : byte { Hand, Creature, Fruit, Egg = 4, Emitter = 8 }
