using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.Creatures;

/// <summary>What a creature's body does for the brain's actions and their CAOS commands (BYIT, TOUC's reach, APPR,
/// WALK): SkeletalCreature's reach and approach over the world.</summary>
public sealed class BodyActions(C2EWorld w)
{
    /// <summary>Close enough to touch (BYIT). With a skeleton: SkeletalCreature::CanReachIt @0042D530
    /// (BYIT @0045BF20 → Creature vtable +0x150). Not while introspective (+0xCFC). From the down foot
    /// (+0x139C/+0x13A0) to "it"'s TrackIt point (+0xD00/+0xD04, WhereShouldCreaturesPressMe):
    /// (float)|dx| ≤ width × 0.8 (GetReachX @0042D510, double constant, unrounded) and
    /// (float)(±dy) ≤ height × 1.25 (GetReachY @0042D520) both ways. The catalogue's "Creature Reach"
    /// is never read. False without a skeleton (no body art).</summary>
    public bool ByIt(Creature c, long it)
    {
        var me = w.Get(c.State.Self);
        var t = w.Get(it);
        if (me == null || t == null) return false;
        if (!w.Bodies.TryGetValue(me.Id, out var bb) || bb.Skel is not Skeleton s || c.State.Introspective) return false;
        Vec2 p = it == c.State.It ? c.State.ItPosition : w.TrackPoint(it);
        float adx = MathF.Abs(s.DownX - p.X), dy1 = p.Y - s.DownY, dy2 = s.DownY - p.Y;
        double rx = (float)me.W * 0.8, ry = (float)me.H * 1.25;
        return adx <= rx && dy1 <= ry && dy2 <= ry;
    }

    /// <summary>SkeletalCreature::ReachOut @0042B5C0 (CAOS TOUC passes 0, its only caller): -1 when it can't reach "it"
    /// (CanReachIt, vtable +0x150); 1 when "it"'s carrier (GetCarrier, AgentFacultyInterface +0x1C) is itself. Else
    /// height = FISTP((float)((float)(down foot y − TrackIt y) / (GetReachY × 0.25f))) clamped 0..3 and distance =
    /// |FISTP((float)((float)(TrackIt x − down foot x) / (GetReachX × 0.33333334f)))|, 3 or more → 2 (x87, to even);
    /// ResetAnimationString (+0xCD0 slot +0x54), then pose height + 4 × distance (table +0x1485, PoseName.txt's reach
    /// poses; with a nonzero argument its head char becomes '4') goes to SetTargetPoseString @0042AF30: false for a new
    /// target, HasTargetPoseStringBeenReached for the same one. No snap: the pose steps move there. Without a
    /// skeleton (no skeleton data, not DS): 1.</summary>
    public int ReachOut(Creature c, Body b, int lookAtIt = 0)
    {
        if (!ByIt(c, w.It(c))) return -1;
        var me = w.Get(c.State.Self)!;
        if (w.Get(w.It(c)) is Agent t && t.Carrier == me.Id) return 1;
        if (b.Skel is not Skeleton s) return 1;
        var p = c.State.ItPosition;
        double ry = (float)me.H * 1.25, rx = (float)me.W * 0.8;    // GetReachY/GetReachX, unrounded (as in ByIt)
        float qy = (float)((float)(s.DownY - p.Y) / (ry * 0.25f));
        float qx = (float)((float)(p.X - s.DownX) / (rx * 0.33333334f));
        int h = (int)MathF.Round(qy, MidpointRounding.ToEven);
        int d = Math.Abs((int)MathF.Round(qx, MidpointRounding.ToEven));
        if (d >= 3) d = 2;
        h = Math.Clamp(h, 0, 3);
        C2EWorld.ResetAnimationString(b);
        var pose = s.PoseString(h + 4 * d).ToCharArray();
        if (lookAtIt != 0) pose[1] = '4';
        return s.SetTargetPose(new string(pose)) ? 1 : 0;
    }

    /// <summary>SkeletalCreature::CannotBeMuchCloser @0042D4C0 (Creature vtable +0x154), which ends
    /// Approach @0042CDF0 when "it" is valid: introspective, or (float)|down foot x − "it" x| ≤
    /// width × 0.8 × 0.7f (x only). Without a skeleton, ByIt.</summary>
    internal bool CannotBeMuchCloser(Creature c, Body b, long it)
    {
        if (b.Skel is not Skeleton s || w.Get(c.State.Self) is not Agent me) return ByIt(c, it);
        if (c.State.Introspective) return true;
        Vec2 p = it == c.State.It ? c.State.ItPosition : w.TrackPoint(it);
        float adx = MathF.Abs(s.DownX - p.X);
        return adx <= (float)me.W * 0.8 * 0.7f;
    }

    /// <summary>APPR, one tick (SkeletalCreature::Approach @0042CDF0): it follows the smell
    /// of the category it attends to (Map::WhichDirectionToFollowCA @0051A860: the room next
    /// door, through a door that lets anything through, whose smell is strictly highest; 7 is
    /// left, 8 right, 0 none). No direction: stimulus 55 + smell. With "it", it walks to "it"
    /// and is done there. Without, it walks 500 px towards the direction, or with none it
    /// starts walking either way when standing and gets stimulus 48. True when it is done.
    /// No time limit: the engine blocks until the brain moves on.</summary>
    public bool Approach(Creature c, Body b)
    {
        var me = w.Get(c.State.Self)!;
        long self = c.State.Self;
        // Walk (vtable +0x14C) first, every tick: the gait as the animation string
        WalkGait(c, b);
        // GetCreatureRoomID (vtable +0x148) @00427A80: the room at the down foot (+0x139C); in none, done
        float fx = b.Skel?.DownX ?? (float)me.CentreX, fy = b.Skel?.DownY ?? (float)me.CentreY;
        Room? room = w.Map.RoomAt(fx, fy);
        if (room == null) { C2EWorld.ResetAnimationString(b); return true; }
        // the attended category (+0x48's +0x14) and its smell (AgentManager::GetSmellIdFromCategoryId @004A1510:
        // the first slot of the 20 holding it, else -1)
        int att = c.Motor.LastAttention;
        int smell = Array.IndexOf(w.Smells.Categories, att);
        int dir = 0;
        {
            // attending its own category (GetCategoryIdOfAgent of +0x2A4, itself): its own rate (GetCAIncrease, +0x5C)
            // is taken out of that smell in its room (Agent::GetRoomID, +0x50: the centre or the cabin's CABV) around
            // the query and put back, whatever CA it emits (at rate 0 a no-op). Every creature category has a smell slot.
            Room? own = att == C2EWorld.CreatureCategory(c) && smell >= 0 ? w.AgentRoom(me) : null;
            if (own != null) w.Automata.AlterCaEmission(own.Id, smell, -me.CaRate);
            // WhichDirectionToFollowCA from the foot room; smell -1: GetRoomProperty writes nothing, every compare
            // is with an unset value, no pick, 0
            if (smell >= 0) dir = w.Map.FollowCa(room, smell, true);
            if (own != null) w.Automata.AlterCaEmission(own.Id, smell, me.CaRate);
        }
        // no direction: stimulus 55 + smell (54 for a category without a smell), from itself
        if (dir == 0) c.Stimulate(55 + smell, 1f, self);
        Agent? t = w.Get(w.It(c));
        b.Timer++;
        if (t != null)
        {
            // a valid "it": not introspective (SetIntrospective, +0x8, false), so the gait's '?' faces TrackIt;
            // done when CannotBeMuchCloser (vtable +0x154)
            c.State.Introspective = false;
            if (CannotBeMuchCloser(c, b, t.Id)) { C2EWorld.ResetAnimationString(b); b.Timer = 0; return true; }
            return false;
        }
        c.State.Introspective = true;
        if (dir is 7 or 8)
        {
            // TrackIt (+0xD00/+0xD04) = the down foot (GetDownFootPosition, vtable +0x194) ± 500 px in x, and not
            // introspective, so the '?' poses face the smell
            c.State.ItPosition = new Vec2(fx + (dir == 7 ? -500f : 500f), fy);
            c.State.Introspective = false;
        }
        else
        {
            // facing away or towards the camera (GetDirection 0 or 1): SetDirection 2 or 3 by one RandQD1 draw,
            // (float)((idum >> 17) * 0x10001 >> 15) * (float)(1/65535) <= 0.5 → 2, i.e. the new idum's top bit clear
            if (b.Skel is Skeleton s && s.Dir is 0 or 1)
            {
                w.Idum = w.Idum * 0x19660Du + 0x3C6EF35Fu;
                s.Dir = (w.Idum >> 31) == 0 ? 2 : 3;
                b.Facing = s.Dir == 2 ? 1 : -1;
            }
            c.Stimulate(48 + dir, 1f, self);
        }
        return false;
    }

    /// <summary>SkeletalCreature::Walk @0042D0D0 (WALK, Approach): the gait whose locus is highest (<see
    /// cref="Skeleton.ChooseGait"/>) becomes the animation string now (SetAnimationString @0042B310, a no-op when
    /// unchanged); the direction is left alone. <see cref="Body.WalkDir"/> marks the string as a gait (ours; its sign
    /// only steers the box walk without body data).</summary>
    public void WalkGait(Creature c, Body b)
    {
        if (b.WalkDir == 0) b.WalkDir = b.Facing < 0 ? -1 : 1;
        int g = Skeleton.ChooseGait(c.State.Gaits, c.Gaits);
        b.Anim = c.Gaits[g] is byte[] gs ? System.Text.Encoding.ASCII.GetString(gs).Split('\0')[0] : "";
        b.Skel?.SetAnimation(b.Anim);
    }
}
