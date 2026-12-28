using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>Eggs and breeding (the DS breeding script's limits) and a scripted NEWC's blocked body build.</summary>
public sealed partial class C2EWorld
{
    // ------------------------------------------------------------------------------------
    // eggs: DS creatureBreeding.cos
    // ------------------------------------------------------------------------------------

    public const int BreedingLimit = 36, ExtraEggsAllowed = 34;  // !DS_game variables.cos
    public long EggsLaid, Hatched;

    public int EggCount => Agents.Count(a => a.Kind == Kind.Egg && !a.Garbage);


    /// <summary>SkeletalCreature::CreateBodyPart @0042E340 calls until the body is built (+0x137C): 17 BuildGalleries
    /// (+0x1374 &lt; 17), then 39 steps of the new CreatureGallery's build state (+0x127C's +4 → 5, the chain in
    /// <see cref="AgeStageStep"/>); the call that reaches 5 sets +0x137C. The first runs in the ctor (Creature::Init's
    /// stage-0 ExpressParticularGenes → CreateSkeleton), the rest one per NEWC pass (FormBodyParts @004280E0), and
    /// Command_NEWC @004579D0 unblocks on the pass after the last: 56 ticks (case `newc`, DS live). Not modelled:
    /// CreatureGallery Part1's FindSlot @0047C210 finding no free slot.</summary>
    public const int NewcBuildCalls = 17 + 39;

    /// <summary>The creature is not in the update list while its egg's NEWC is blocked.</summary>
    internal partial bool InNewc(Agent a) => NewcBuilding.Contains(a.Id);

    /// <summary>Creatures made by a scripted NEWC that is still blocked (CaosHost's NEWC).</summary>
    public readonly HashSet<long> NewcBuilding = new();

    /// <summary>AgentManager's ourCreatureCollection: a NEWC'd creature joins it only at unblock
    /// (AddCreatureToUpdateList), so Stimulus::Process, shouts and creature searches skip it while it builds.
    /// Order approx: ours is NEWC order, DS's push_back at unblock.</summary>
    internal IEnumerable<Creature> CollectionCreatures => Creatures.Values.Where(c => !NewcBuilding.Contains(c.State.Self));

    /// <summary>AgentManager::AddCreatureToUpdateList @004A2570, when a scripted NEWC's body is built: the creature joins
    /// ourAgentList at the front (newest: the end of <see cref="Agents"/>), ourAgentMap, ourFGSMap (ENUM finds it from
    /// now on) and ourCreatureCollection at the back. Ours added the agent at NEWC time, so agents made during the 56
    /// build ticks sat newer than it. Safe in RunTick's backward loop: the creature is newer than the agent running the
    /// NEWC, so the move never shifts the current index. Not modelled: the creature collection's own order (ours is the
    /// Creatures dictionary, filled at NEWC time).</summary>
    /// <summary>The last CreateBodyPart call of a NEWC build (@0042E340, the pass before the unblock): the body's
    /// unique plane (AgentManager::UniqueCreaturePlane, one RandQD1 draw or more) into +0x13AC, the body built from it.</summary>
    public void NewcDrawPlane(Agent a) => a.Plane = a.NormalPlane = UniqueCreaturePlane(a.Id);

    public void NewcBuildDone(Agent a)
    {
        NewcBuilding.Remove(a.Id);
        if (Agents.Remove(a)) Agents.Add(a);
    }
}
