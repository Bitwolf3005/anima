namespace Anima.C2E.World;

/// <summary>The creature's tail of the per-agent stage list (Engine/World/Tick.cs <c>StagesFor</c> appends it to the
/// common head stages). Kept on the Creatures side so the engine's agent update names no creature system.</summary>
public sealed partial class C2EWorld
{
    /// <summary>SkeletalCreature::Update @0042AFF0: Agent::Update @0048F260 (HandleMovement, the fall, with a valid
    /// position +0xC4C; then the timer and UpdateVM(5)), Creature::OwnUpdate (the faculties), the pose step (no
    /// life-state test: a dead creature still falls and poses), then pregnancy and air.</summary>
    private partial Stage[] CreatureTail() =>
    [
        new(AgentStage.CreatureNewc, a => !InNewc(a)),                     // NEWC still building the body: nothing more
        new(AgentStage.CreatureFall, a => { if (!a.InvalidPosition && BodyArt != null) Bodies.SkeletonWalk(Creatures[a.Id], Bodies[a.Id], a, moveOnly: true); return true; }, Stop: true),
        new(AgentStage.CreatureCa, a => { Automata.HandleCa(a); Placement.CheckSizeChange(a); return true; }),
        new(AgentStage.CreatureInput, a => { if ((a.Imsk & Input.Mask) != 0) HandleInputEvents(a); return true; }, Stop: true),
        new(AgentStage.CreatureVm, a => { Scripting!.Of(a).Update(); return true; }, Stop: true),   // a new script's first instruction already ran in Execute
        new(AgentStage.Faculties, a => { Creatures[a.Id].OwnUpdate((uint)a.UpdateCount); return true; }, Stop: true),   // +A90 % 4 == +E30; IBrain/IBiochemistry
        new(AgentStage.CreaturePosition, a => !a.InvalidPosition),          // +0xC4C (unborn, off the map): no pose step, hands, pregnancy, air
        new(AgentStage.Pose, a =>
        {
            Bodies.Walk(Creatures[a.Id], Bodies[a.Id], a);
            if (Bodies[a.Id].HoldingHands) Bodies.HoldHandsWithThePointer(a);
            return true;
        }, Stop: true),
        new(AgentStage.CreatureTail, a => { Creatures[a.Id].SkeletalTail((uint)a.UpdateCount); return true; }),
    ];
}
