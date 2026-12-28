namespace Anima.C2E.Creatures;

/// <summary>
/// A creature's body: what it holds, where it walks, its pose. Its scripts run on its CAOS VM.
/// </summary>
public sealed class Body : IAgentBody
{
    public long Id;
    public long Held;
    /// <summary>-1 left, 1 right.</summary>
    public int Facing = 1;
    /// <summary>A counter for run reports (not saved): scripts started per event, by the brain or by message.</summary>
    public readonly int[] Starts = new int[72];
    /// <summary>Walking: -1 left, 1 right, 0 standing.</summary>
    public int WalkDir;
    public bool AtWall;
    /// <summary>SkeletalCreature +0x1398 (and +0x1278, set and cleared with it): holding hands with the pointer
    /// (C2EWorld.StartHoldingHands). Saved since version 30.</summary>
    public bool HoldingHands;
    /// <summary>+0x147C: the animation cursor waits (holding hands, the mouse near the down foot). Saved since 30.</summary>
    public bool AnimHold;
    /// <summary>The running script's POSE or ANIM: "" = stand (pose 12), "039" = one pose, else an
    /// animation string such as "053054055056R". Saved since version 11.</summary>
    public string Anim = "";
    /// <summary>The engine's skeleton walk, for its life stage (saved since version 7).
    /// Null without body data, or while carried.</summary>
    public Skeleton? Skel;
    public int SkelStage = -1;
    /// <summary>The next age stage's body parts being loaded (SkeletalCreature::PrepareForAgeing @0042F1F0): +0x1390 (the
    /// stage; -1 = none, i.e. +0x1280 = 0) and +0x1378 (BuildGalleries calls so far, 17 before the swap).</summary>
    public int NextStage = -1, Builds;
    /// <summary>Body +0x350 (Body::SetPregnancyStage @00423400; 0 from the ctor, Body::Write saves it): the pregnant
    /// body's image set. Saved since version 35.</summary>
    public int PregnancyStage;
    /// <summary>Creature +0xCF4 (Creature::RememberThatYouAreBeingTracked @00418C30, from Camera::Track/StopTracking;
    /// saved by Creature::OwnWrite). Saved since version 46.</summary>
    public bool BeingTracked;
    /// <summary>The life stage whose genes last filled the creature's TintManager (+0x1394): ReadAppearanceGenes @0042DFE0 from
    /// CreateSkeleton @0042BE40 (the creature's stage) and from the first PreloadBodyPartsForNextAgeStage @0042EF90 call
    /// (the next stage, before the deferred reload). -1: none yet (TintManager ctor @0048A8A0: all five 128). Saved since 47.</summary>
    public int TintStage = -1;
    /// <summary>Ticks of the current APPR (the "APPR runs past 600 ticks" probe).</summary>
    public int Timer;

    public void Stop()
    {
        Timer = 0;
        WalkDir = 0;
        Anim = "";
    }

    // IAgentBody: the engine's view of the body (the SkeletalCreature overrides). Skeleton members assume HasSkeleton.
    long IAgentBody.Held { get => Held; set => Held = value; }
    bool IAgentBody.BeingTracked { get => BeingTracked; set => BeingTracked = value; }
    public bool HasSkeleton => Skel != null;
    public (float Left, float Top, float Right, float Bottom) Box => (Skel!.Left, Skel.Top, Skel.Right, Skel.Bottom);
    public (float x, float y) PickUpPoint => Skel!.Points[4];
    public float PressX => Skel!.Points[0].x;
    public bool LocationValid(WorldMap map, int perm) =>
        map.IsCreatureLocationValid(Skel!.Points[1].x, Skel.Points[1].y, Skel.Points[2].x, Skel.Points[2].y, Skel.Top, perm);
    public bool MoveToSafePlaceGivenCurrentLocation(WorldMap map, int perm) => Skel!.MoveToSafePlaceGivenCurrentLocation(map, perm);
    public void MoveTo(float x, float y) => Skel!.MoveTo(x, y);
    public void MoveBy(float dx, float dy) => Skel!.MoveBy(dx, dy);
    public void Plot() => Skel?.Plot();
    public IEnumerable<(int x, int y, int w, int h)> Images() => Skel!.Images();
}
