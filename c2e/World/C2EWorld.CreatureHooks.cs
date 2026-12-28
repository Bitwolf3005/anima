namespace Anima.C2E.World;

/// <summary>What the engine world asks of the creature side (Embodiment), declared here and implemented there as
/// partial methods, so the engine folders do not call into Embodiment members.</summary>
public sealed partial class C2EWorld
{
    /// <summary>The creature-only update stages that follow the shared head stages (implemented in C2EWorld.CreatureStages.cs).</summary>
    private partial Stage[] CreatureTail();

    /// <summary>True while NEWC is still building this creature's body (C2EWorld.Breeding.cs).</summary>
    internal partial bool InNewc(Agent a);

    /// <summary>Moves a creature riding in a vehicle's cabin with it (C2EWorld.Bodies.cs).</summary>
    private partial void MoveInCabin(Agent a, Agent v, Cabin cc);

    /// <summary>The agent a creature holds, or 0 (C2EWorld.CreatureHost.cs; ICreatureHost).</summary>
    public partial long GetCarried(long agent);

    /// <summary>Agent::GetMovementStatus: 0 free, 1 the pointer, 2 floating, 3 in a vehicle, 4 carried (C2EWorld.CreatureHost.cs).</summary>
    public partial int GetMovementStatus(long agent);

    /// <summary>Queues a message to an agent's script (CreatureActions.cs).</summary>
    public partial void Message(long to, int msg, long from, int p1 = 0, int p2 = 0);

    /// <summary>A creature walked into a wall: the stimulus and the hit side (C2EWorld.Bodies.cs).</summary>
    internal partial void WallHit(Creature c, int side = -1);

    /// <summary>Marks a moniker's genome file to go to the attic when the agent goes (C2EWorld.CreatureHost.cs).</summary>
    public partial void MarkGenomeFileForAttic(string moniker);

    /// <summary>Music mood, threat and the health figure, from the creatures (C2EWorld.MusicMood.cs).</summary>
    internal partial (float mood, float threat, int health) MoodAndThreat();

    /// <summary>Message 13: the creature starts holding hands with the pointer (C2EWorld.Bodies.cs).</summary>
    public partial void StartHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2);

    /// <summary>Message 14 or NOHH: the creature stops holding hands with the pointer (C2EWorld.Bodies.cs).</summary>
    public partial void StopHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2);
}
