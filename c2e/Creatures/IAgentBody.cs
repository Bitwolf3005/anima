namespace Anima.C2E.Creatures;

/// <summary>What the engine asks of a creature's body: the SkeletalCreature overrides of Agent's virtuals (MoveTo,
/// MoveBy, pick-up points, room-system tests, plot order) plus the creature's hold (+0xB78) and tracked flag. The
/// engine (Engine/World) calls these through <see cref="C2EWorld.BodyOf"/> and never names the skeleton; the
/// creature side (<c>Creatures/World/Body.cs</c>) implements them. Members marked "skeleton" need
/// <see cref="HasSkeleton"/>.</summary>
public interface IAgentBody
{
    /// <summary>Agent+0xB78 for a creature: the agent it holds (0: none).</summary>
    long Held { get; set; }
    /// <summary>A camera tracks it (Camera::Track / StopTracking tell the creature).</summary>
    bool BeingTracked { get; set; }
    /// <summary>The body is built (SkeletalCreature +0x1358).</summary>
    bool HasSkeleton { get; }

    /// <summary>Skeleton: its box (left, top, right, bottom).</summary>
    (float Left, float Top, float Right, float Bottom) Box { get; }
    /// <summary>Skeleton: extreme point 4 (+0x13EC, the right hand), where it picks agents up from.</summary>
    (float x, float y) PickUpPoint { get; }
    /// <summary>Skeleton: the head press point's x (+0x13CC), where it is picked up from.</summary>
    float PressX { get; }
    /// <summary>Skeleton: SkeletalCreature::TestRoomSystemLocation @00428D80, feet and top valid in the room system.</summary>
    bool LocationValid(WorldMap map, int perm);
    /// <summary>Skeleton: SkeletalCreature::MoveToSafePlaceGivenCurrentLocation @00428990 (true: moved).</summary>
    bool MoveToSafePlaceGivenCurrentLocation(WorldMap map, int perm);
    /// <summary>Skeleton: SkeletalCreature::MoveTo @00428B00 (box top left to (x, y)).</summary>
    void MoveTo(float x, float y);
    /// <summary>Skeleton: SkeletalCreature::MoveBy @00428C00 (the down foot moves).</summary>
    void MoveBy(float dx, float dy);
    /// <summary>Skeleton: SkeletalCreature::UpdatePlotOrder @0042A900 (part order only; the engine re-planes the held agent).</summary>
    void Plot();
    /// <summary>Skeleton: the body, limb, ear and hair images on screen (x, y, w, h), for visibility.</summary>
    IEnumerable<(int x, int y, int w, int h)> Images();
}
