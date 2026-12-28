namespace Anima.Terrarium;

/// <summary>Which of <see cref="WorldSetup"/>'s option groups a <see cref="WorldCommand"/> takes.</summary>
[Flags]
enum WorldParts { None = 0, Save = 1, Build = 2, Creatures = 4, Tally = 8, All = Save | Build | Creatures }
