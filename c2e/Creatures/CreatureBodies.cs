using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.Creatures;

/// <summary>The creatures' bodies by agent id, and what moves them: the skeleton's walk, fall, cabin and age steps,
/// OBST, and holding hands with the pointer.</summary>
public sealed class CreatureBodies(C2EWorld w) : Dictionary<long, Body>
{
    /// <summary>Where DS leaves a NEWC'd creature until its hatch script moves it: Agent::Init @0048C950 sets the
    /// position to (-9876, -9876) (0xC61A5000) and +0xC4C, SkeletalCreature::SetupDefaults @004295F0 the feet
    /// there too, so the creature stands with its down foot at (-9876, -9876) (ds-start save: 40×69 at -9890,
    /// -9945). Its pose is SetupDefaults' default string @005E20F0 "112212212011200" (current +0x13FC and target +0x140C;
    /// the ds-start save's unborn founder holds it, direction '1'), not a genome pose. The skeleton is kept (DS's always
    /// exists: PUPT/PUHL and a carry read its points).</summary>
    public void Park(Agent a, Creature c)
    {
        const float Off = -9876f;
        a.InvalidPosition = true;
        a.Carrier = 0;
        if (w.BodyArt?.Body(c, c.Life.Stage) is { } data)
        {
            var s = NewSkeleton(c, data);
            s.Built(w.LimbBuffer, false);
            s.RightDown = true;                                     // SetupDefaults: +0x139B = 1
            s.Place(Off, Off, "112212212011200");
            (a.X, a.Y, a.W, a.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
            if (TryGetValue(a.Id, out var b)) { b.Skel = s; b.SkelStage = b.TintStage = c.Life.Stage; }
        }
        else (a.X, a.Y) = (Off - a.W / 2, Off - a.H);
    }

    /// <summary>
    /// The engine's walk: WALK plays the gait whose locus is
    /// highest (SkeletalCreature::Walk @0042D0D0) and the creature moves only by planting feet
    /// (<see cref="Skeleton"/>), one pose step every second tick; standing, it holds pose 12. Its box
    /// is the skeleton's bounding box. A map edge pushes the skeleton back (stim 7 once, as before).
    /// False if it has no body data, so the box walk runs.
    /// </summary>
    /// <summary>Counts of what the map foot test did (a probe; not saved).</summary>
    public sealed class FootCounts
    {
        public int Tests, Swaps, Blocked, Falls, Up, Down;
        public float MaxUp, MaxDown;
        public void Add(FootResult f)
        {
            Tests++; if (f.Swap) Swaps++; if (f.Blocked) Blocked++; if (f.Fall) Falls++;
            if (f.SlopeUp > 0) { Up++; MaxUp = Math.Max(MaxUp, f.SlopeUp); }
            if (f.SlopeDown > 0) { Down++; MaxDown = Math.Max(MaxDown, f.SlopeDown); }
        }
        public override string ToString() =>
            $"{Tests} tests, {Swaps} steps, {Blocked} at a wall, {Falls} falls, uphill {Up} (max {MaxUp:0.###}), downhill {Down} (max {MaxDown:0.###})";
    }
    public readonly FootCounts FootStats = new();

    /// <summary>The skeleton's tick. <paramref name="moveOnly"/>: Agent::Update's HandleMovement part (the fall, before
    /// the scripts and faculties); otherwise SkeletalCreature::Update's pose step (after them).</summary>
    internal bool SkeletonWalk(Creature c, Body b, Agent a, bool moveOnly = false)
    {
        var cab = a.Carrier != 0 ? w.Get(a.Carrier) is Agent v && v.Vehicle is Cabin cc ? (v, cc) : default : default;
        // SkeletalCreature::Update @0042AFF0, on an even +A90 (or every tick when App+0x99, the game variable
        // "engine_SkeletonUpdateDoubleSpeed" (SkeletonDoubleSpeed), or +0x1278, holding hands with the pointer, is set):
        // the pose steps in every life state unless +0xC10 = 0 (it falls; tested after this tick's movement, below)
        // or the movement status (+0xB6C) is 2 (floating) or 4 (carried), which
        // only refresh the head (CreatureHead::SetCurrentPoseString @004219E0, presentation). In a vehicle (3) it steps.
        bool step = (a.UpdateCount & 1) == 0 || w.SkeletonDoubleSpeed || b.HoldingHands;
        // the head-only refresh (+0xC10 = 0, or status 4 or 2): CreatureHead::SetCurrentPoseString @004219E0 with the
        // current direction, expression and eyes → SetHeadImage (FACE reads it); the view base stays
        void HeadOnly(Skeleton k)
        {
            if (moveOnly || !step) return;
            k.Expression = c.State.FacialExpression; k.Eyes = c.State.EyeState;
            k.SetHeadImage();
        }
        if (a.Carrier != 0 && cab.v == null)                           // carried: the skeleton stays, MoveToCarrier moves it
        {
            if (b.Skel != null) HeadOnly(b.Skel);
            return b.Skel != null;
        }
        // a new life stage doesn't rebuild the skeleton here: PrepareForAgeing defers it to the pose steps (AgeStageStep)
        if (b.Skel == null)
        {
            var data = w.BodyArt!.Body(c, c.Life.Stage);
            if (data == null) return false;
            float x = b.Skel?.DownX ?? (float)a.CentreX;
            b.Skel = NewSkeleton(c, data);
            b.Skel.Dir = b.Facing < 0 ? 3 : 2;
            b.Skel.Built(w.LimbBuffer, false);
            b.SkelStage = b.TintStage = c.Life.Stage;
            b.Skel.Place(x, (float)w.Map.CreatureFloor(x, a.CentreY, a.Perm) - 0.1f, StandPose);
        }
        var s = b.Skel;
        if (a.Floating && a.Carrier == 0) { HeadOnly(s); return true; }   // floating (status 2): Floaters.Move moved it in HandleMovement, no fall, no pose step
        if (moveOnly)
        {
            if (cab.v != null) { if (a.Moving) FallInCabin(c, a, s, cab.v, cab.cc); }
            else if (a.Moving) Fall(c, a, s);
            return true;
        }
        s.Expression = c.State.FacialExpression; s.Eyes = c.State.EyeState;    // +0x147D, +0x1480
        s.TrackX = c.State.ItPosition.X; s.Introspective = c.State.Introspective; s.HoldCursor = b.AnimHold; s.HoldingHands = b.HoldingHands;
        // the head's '?' (MoveTowardsTargetPoseString @0042ABC0): no valid "it" (+0xCF8) gives 1, else it
        // looks at TrackIt (+0xD00/+0xD04); within 16 px, 5 when it's plane (vtable +0x80) is below ours
        var itAgent = w.Get(w.It(c));
        s.It = itAgent != null ? (c.State.ItPosition.X, c.State.ItPosition.Y) : null;
        s.ItBehind = itAgent != null && itAgent.Plane < a.Plane;
        // Walk @0042D0D0 only sets the gait as the animation string: the direction stays the skeleton's (+0x139A,
        // DIRN, or a pose's digit / '?' towards TrackIt), so no turn here
        if (b.WalkDir != 0) s.SetAnimation(b.Anim);                     // the gait WalkGait chose
        else if (b.Anim.Length == 3) s.ShowPose(int.Parse(b.Anim));    // the script's POSE
        else if (b.Anim.Length > 3) s.SetAnimation(b.Anim);              // ... or ANIM
        // else: an empty animation string (ResetAnimationString): SkeletalCreature::Update applies nothing, the
        // pose steps go on towards the current target and hold there
        if (cab.v != null)
        {   // in a vehicle (movement status 3): the pose step as on a map (none while falling, +0xC10 = 0), then
            // UpdateFeet's cabin test (Map::TestNewUpFootInRectangle); a side hit sets WALL and runs event 7
            if (a.Moving) { HeadOnly(s); step = false; }
            if (step)
            {
                c.State.MuscleEnergyUsed.Value = s.Step();   // +0x2A48 zeroed, then MoveTowardsTargetPoseString adds
                if (s.Dir >= 2) b.Facing = s.Dir == 2 ? 1 : -1;
                do
                {
                    var (l, r, t, bt) = CabinRect(cab.v, cab.cc);   // float-rounded sides
                    var (hit, side) = s.FeetInRect((float)l, (float)r, (float)t, (float)bt);
                    if (TraceFeet) Console.Error.WriteLine($"[cabfeet] tick {w.Tick} {a.Id} rect {l},{r},{t},{bt} down {s.DownX},{s.DownY} up {s.UpX},{s.UpY} rd {s.RightDown} body {s.Left}..{s.Right} hit {hit} {side}");
                    if (hit) WallHit(c, side);
                    b.AtWall = hit;
                } while (!a.Moving && AgeStageStep(c, b, s));      // a reload runs UpdateFeet again
                w.Placement.PlotCarried(a);
            }
            a.X = s.Left; a.Y = s.Top; a.W = s.Right - s.Left; a.H = s.Bottom - s.Top;
            return true;
        }
        // Agent::Update → HandleMovementWhenAutonomous @00429070, before the pose step: a falling creature (+0xC10 = 0,
        // ours a.Moving) moves by Map::MoveCreatureInsideRoomSystem; a foot on a floor lands it (+0xC10 = 1, that foot
        // down). Then the skeleton is laid out from the down foot and committed; a hit runs event 6 (DS 4 0 0 6, IMPACT)
        // with WALL and the velocity at the hit. While it falls, SkeletalCreature::Update takes no pose step.
        // (the fall itself ran in the movement phase, Fall, before the scripts and faculties)
        if (a.Moving) { HeadOnly(s); step = false; }     // still falling (+0xC10 = 0); a landing this tick steps at once
        if (step)
        {
            c.State.MuscleEnergyUsed.Value = s.Step();   // +0x2A48 zeroed, then MoveTowardsTargetPoseString adds
            if (s.Dir >= 2) b.Facing = s.Dir == 2 ? 1 : -1;            // a pose's direction digit turns it
            MapFeet(c, b, a, s);
            if (!a.Moving && AgeStageStep(c, b, s)) MapFeet(c, b, a, s);   // a reload runs UpdateFeet again
            w.Placement.PlotCarried(a);
        }
        a.X = s.Left; a.Y = s.Top; a.W = s.Right - s.Left; a.H = s.Bottom - s.Top;
        return true;
    }

    /// <summary>SkeletalCreature::Update @0042AFF0's age block, after the pose step while +0xC10 is still set (not falling):
    /// ContinueLoadingDataForNextAgeStage @0042F450 (+0x1280 and +0x1279: a stage is pending), the life stage (LifeFaculty
    /// +0x48) below 8, then PreloadBodyPartsForNextAgeStage @0042EF90: 17 calls each build one gallery (BuildGalleries,
    /// +0x1378 < 17, presentation); after that each call is one step of the new CreatureGallery's (+0x1280) build state
    /// +4 (CreatureGallery::CreateGallery @0047C3F0 → SharedGallery::CreateGallery @00486B90, incremental → one
    /// AddCompressedCreature @0047BD10 per call): state 0 Part1 (1 call), 1 Part2 (17 galleries + 1), 2 Part3 (1), 3 Part4
    /// (17 + 1), 4 the Gallery (1) → 5: 39 calls. The call that reaches 5 swaps the gallery in and runs ReloadSkeleton
    /// @0042C110 for +0x1390. Not modelled: Part1's FindSlot @0047C210 finding no free slot in the creature gallery file
    /// (state 5 at the first step). True when the skeleton was reloaded (the caller then runs UpdateFeet, the rest of
    /// UpdateSkeleton @0042AA80).</summary>
    bool AgeStageStep(Creature c, Body b, Skeleton s)
    {
        if (b.NextStage < 0 || c.Life.Stage >= 8) return false;
        b.TintStage = b.NextStage;                                      // ReadAppearanceGenes when +0x1388 != +0x1390
        if (b.Builds < 17) { b.Builds++; return false; }               // BuildGalleries, +0x1378
        if (++b.Builds < 17 + 39) return false;                         // AddCompressedCreature, +0x1280's +4 → 5
        int stage = b.NextStage;
        b.NextStage = -1; b.Builds = 0;                                 // +0x1280 = 0, +0x1378 = 0, +0x138C = 1
        if (w.BodyArt!.Body(c, stage) is not { } data) return false;
        s.Reload(data);
        s.Built(w.LimbBuffer, true);
        b.SkelStage = stage;
        if (TraceFeet) Console.Error.WriteLine($"[age] tick {w.Tick} {c.State.Self} reload stage {stage} down {s.DownX},{s.DownY} dir {s.Dir}");
        return true;
    }

    /// <summary>A new skeleton's head part as CreateBodyPart @0042E340 builds it: +0x260 mirror = GAME
    /// "engine_mirror_creature_body_parts" (World::GetGameVar makes a missing one int 0; CAOSVar::Get's raw word) == 1,
    /// +0x364 the head sprite's image count; expression and eyes for the first SetCurrentPoseString.</summary>
    Skeleton NewSkeleton(Creature c, SkeletonBody data)
    {
        bool mirror = false;
        if (w.Settings != null)
        {
            var v = w.Settings.Get("engine_mirror_creature_body_parts");
            mirror = v.Kind == ValueKind.Int ? v.Int == 1
                   : v.Kind == ValueKind.Float && BitConverter.SingleToInt32Bits(v.Float) == 1;
        }
        return new Skeleton(data, c.Poses, c.Gaits)
        {
            HeadMirror = mirror, HeadImageCount = data.HeadCount, HeadStem = data.HeadStem,
            Expression = c.State.FacialExpression, Eyes = c.State.EyeState,
        };
    }

    /// <summary>SkeletalCreature::PrepareForAgeing @0042F1F0 (LifeFaculty's ForceAgeing/Update ask before each stage):
    /// false while the last stage's parts are still pending (+0x1280), else the next stage's gallery is started
    /// (+0x1279 = 1, +0x138C = 0, +0x1390 = the stage) and CreateSkeleton @0042BE40, run by the same ageing's
    /// ReadFromGenome, returns at once (+0x1279 = 1): the skeleton is reloaded by later pose steps (<see cref="AgeStageStep"/>).
    /// Without body data (no skeleton model) the stage is never deferred.</summary>
    public bool PrepareForAgeing(Creature c, int nextStage)
    {
        if (w.BodyArt == null || !TryGetValue(c.State.Self, out var b)) return true;
        if (b.NextStage >= 0) return false;
        b.NextStage = nextStage;
        if (TraceFeet) Console.Error.WriteLine($"[age] tick {w.Tick} {c.State.Self} prepare stage {nextStage}");
        return true;
    }

    /// <summary>UpdateFeet @0042A1F0 on a DS map, after a pose step (or a reload).</summary>
    void MapFeet(Creature c, Body b, Agent a, Skeleton s)
    {
        var f = s.Feet(w.Map, a.Perm);
        FootStats.Add(f);
        if (TraceFeet) Console.Error.WriteLine($"[feet] tick {w.Tick} {a.Id} ev {w.RunningEvent(c)} down {f.DownX},{f.DownY} blk {f.Blocked} swap {f.Swap} rd {s.RightDown} fall {f.Fall} box {s.Left},{s.Bottom} dir {s.Dir} pd {s.PoseDir} tgt {s.Target} wd {b.WalkDir} gait {Skeleton.ChooseGait(c.State.Gaits, c.Gaits)} {(b.WalkDir != 0 ? s.Gait(Skeleton.ChooseGait(c.State.Gaits, c.Gaits)) : b.Anim)}");
        c.State.SlopeUp.Value = f.SlopeUp; c.State.SlopeDown.Value = f.SlopeDown;
        // no floor under the up foot: UpdateFeet sets +0xC10 = 0 and the velocity to (0, 0) (DAT_0060e0f0, a zero
        // Vector2D); the creature falls from the next tick's movement
        if (f.Fall) { a.Moving = true; a.Vx = a.Vy = 0; }
        if (f.Blocked) WallHit(c, f.WallSide);
        b.AtWall = f.Blocked;
    }

    /// <summary>HandleMovementWhenAutonomous @00429070 for a falling creature (+0xC10 = 0, ours a.Moving):
    /// Map::MoveCreatureInsideRoomSystem moves the down foot; a foot on a floor lands it; the skeleton is laid out and
    /// committed; a hit runs event 6 with WALL and the velocity at the hit.</summary>
    void Fall(Creature c, Agent a, Skeleton s)
    {
        var pos = ((double)s.DownX, (double)s.DownY);
        var vel = (a.Vx, a.Vy);
        var mv = w.PhysicsModel.MoveCreature(w.Map, new(s.Points[1], s.Points[2], s.Top), ref pos, ref vel, a.Attr, a.Perm,
                                           a.Motion);
        (a.Vx, a.Vy) = vel;
        s.DownX = (float)pos.Item1; s.DownY = (float)pos.Item2;
        if (mv.Landed) { a.Moving = false; s.RightDown = mv.Foot == 1; }
        if (TraceFeet) Console.Error.WriteLine($"[fall] tick {w.Tick} {a.Id} ev {w.RunningEvent(c)} life {c.Life.State} down {s.DownX},{s.DownY} v {a.Vx},{a.Vy} hit {mv.Hit} land {mv.Landed} wall {mv.Wall} attr {a.Attr} perm {a.Perm} g {a.Accg} top {s.Top} feet {s.Points[1]} {s.Points[2]}");
        s.Layout(); s.Commit();
        a.X = s.Left; a.Y = s.Top; a.W = s.Right - s.Left; a.H = s.Bottom - s.Top;
        if (mv.Hit)
        {
            a.Wall = mv.Wall;
            w.ScriptOf(c).Execute(6, a, EngineValue.Of((float)mv.Vc.X), EngineValue.Of((float)mv.Vc.Y));
        }
    }

    /// <summary>A cabin's sides in world coordinates, as HandleMovementWhenInVehicle/UpdateFeet build them: CABN
    /// (+cd4 left, +cd8 right, +cd0 top, +cdc bottom) plus the vehicle's position (+bcc, +bd0), each rounded to float.</summary>
    static Bounds CabinRect(Agent v, Cabin cc) =>
        new((float)(cc.Left + v.X), (float)(cc.Right + v.X), (float)(cc.Top + v.Y), (float)(cc.Bottom + v.Y));

    /// <summary>OBST @00454330: TARG's GetDistanceToObstacle (vtable +0x54). Agent::GetDistanceToObstacle @0048D030 and
    /// SkeletalCreature::GetDistanceToObstacle @00428F30: movement status 0 tests the room system with PERM, 3 the
    /// vehicle's cabin (CabinRect, no PERM), any other status (floating, carried, the hand) returns FLT_MAX. A creature
    /// tests its feet (+0x13D4, +0x13DC) and top (+0x13C4) instead of its box.</summary>
    public double ObstacleDistance(Agent a, int dir, float range)
    {
        int st = w.GetMovementStatus(a.Id);
        if (st != 0 && st != 3) return PhysicsCore.FltMax;
        Skeleton? sk = a.Kind == Kind.Creature && TryGetValue(a.Id, out var bd) ? bd.Skel : null;
        var shape = sk != null ? new CreatureShape(sk.Points[1], sk.Points[2], sk.Top) : default;
        var box = new Box(a.X + a.CoreB, a.Y + a.CoreA, a.CoreW, a.CoreH);   // core pos (+BC4) and size (+C68)
        if (st == 0)
            return sk != null ? w.PhysicsModel.CreatureObstacleDistance(w.Map, shape, dir, range, a.Perm)
                              : w.PhysicsModel.ObstacleDistance(w.Map, box, dir, range, a.Perm);
        if (w.Get(a.Carrier) is not Agent v || v.Vehicle is not Cabin cc) return PhysicsCore.FltMax;
        var cabin = CabinRect(v, cc);
        return sk != null ? w.PhysicsModel.CreatureObstacleDistanceInRect(shape, dir, range, cabin)
                          : w.PhysicsModel.ObstacleDistanceInRect(box, dir, range, cabin);
    }

    /// <summary>Agent::HandleMovementWhenInVehicle @00490730 (movement status 3, +0xC10 = 0): Map::MoveAgentInsideRectangle
    /// against the cabin with the core size, ELAS, AERO, FRIC, ACCG and physics = attr 128; the velocity is stored, then
    /// the agent's MoveTo (vtable +0x40; a vehicle shifts its own passengers); a stop sets +0xC10 = 1; a hit sets WALL and
    /// runs event 6 with the velocity at the hit.</summary>
    internal void MoveInCabin(Agent a, Agent v, Cabin cc)
    {
        var cabin = CabinRect(v, cc);
        // the engine passes the core position (+0xBC4/+0xBC8) and core size, and moves the agent to the result as is
        var cp = a.CorePosOf((float)PhysicsCore.F(a.X), (float)PhysicsCore.F(a.Y));
        var pos = ((double)cp.x, (double)cp.y);
        var vel = (a.Vx, a.Vy);
        var mv = w.PhysicsModel.MoveAgentInRect(ref pos, ref vel, (a.CoreW, a.CoreH), (a.Attr & 128) != 0,
                                              a.Motion, cabin);
        (a.Vx, a.Vy) = vel;
        double x = a.X, y = a.Y;
        (a.X, a.Y) = pos;
        w.Placement.ShiftPassengers(a, a.X - x, a.Y - y);
        if (mv.Stop) a.Moving = false;
        if (mv.Hit && a.Script != null)
        {
            a.Wall = mv.Wall;
            a.Script.Execute(6, a, EngineValue.Of((float)mv.Vc.X), EngineValue.Of((float)mv.Vc.Y));
        }
    }

    /// <summary>SkeletalCreature::HandleMovementWhenInVehicle @00429360: only while falling (+0xC10 = 0), the down foot
    /// moves by Map::MoveCreatureInsideRectangle (physics = attr 128, ELAS, AERO, ACCG); a foot on the cabin floor lands it
    /// (+0xC10 = 1, that foot down); the skeleton is laid out and committed; a hit sets WALL and runs event 6 with the
    /// velocity at the hit.</summary>
    void FallInCabin(Creature c, Agent a, Skeleton s, Agent v, Cabin cc)
    {
        var cabin = CabinRect(v, cc);
        var pos = ((double)s.DownX, (double)s.DownY);
        var vel = (a.Vx, a.Vy);
        var mv = w.PhysicsModel.MoveCreatureInRect(new(s.Points[1], s.Points[2], s.Top), ref pos, ref vel,
                                                 (a.Attr & 128) != 0, a.Motion, cabin);
        (a.Vx, a.Vy) = vel;
        s.DownX = (float)pos.Item1; s.DownY = (float)pos.Item2;
        if (mv.Landed) { a.Moving = false; s.RightDown = mv.Foot == 1; }
        if (TraceFeet) Console.Error.WriteLine($"[cabfall] tick {w.Tick} {a.Id} rect {cabin} down {s.DownX},{s.DownY} v {a.Vx},{a.Vy} hit {mv.Hit} land {mv.Landed} wall {mv.Wall} feet {s.Points[1]} {s.Points[2]} top {s.Top}");
        s.Layout(); s.Commit();
        a.X = s.Left; a.Y = s.Top; a.W = s.Right - s.Left; a.H = s.Bottom - s.Top;
        if (mv.Hit)
        {
            a.Wall = mv.Wall;
            w.ScriptOf(c).Execute(6, a, EngineValue.Of((float)mv.Vc.X), EngineValue.Of((float)mv.Vc.Y));
        }
    }

    /// <summary>A wall hit in UpdateFeet @0042A1F0 (both hit branches) runs the creature's event 7 (agent
    /// vtable +8), DS creatureDoneTo.cos <c>scrp 4 0 0 7</c>: <c>inst doif movs = 0 stim writ targ 0 1</c>
    /// (disappointment; a walking creature's MOVS is 0). Like any event script it replaces the running script
    /// unless that is locked, and the motor faculty then restarts the decision.
    /// DS sets WALL (+C14) to the side first, then calls the event with FROM = the creature (+2A4, its own handle);
    /// under caos that runs DS's 4 0 0 7 on the VM. The box walk and cabins pass no side (-1: keep).</summary>
    static readonly bool TraceFeet = Environment.GetEnvironmentVariable("TERR_TRACE_FEET") == "1";
    internal void WallHit(Creature c, int side)
    {
        if (side >= 0 && w.Get(c.State.Self) is { } me) me.Wall = side;
        w.FireScript(c, 7);
    }

    /// <summary>The pose a creature holds when not walking (pose 12, "Stand", PoseName.txt).</summary>
    const int StandPose = 12;

    internal void Walk(Creature c, Body b, Agent a)
    {
        if (w.BodyArt != null) SkeletonWalk(c, b, a);                  // no body art: no walk
    }

    // --- holding hands with the pointer -------------------------------------------------------------------------------

    /// <summary>SkeletalCreature::StartHoldingHandsWithThePointer @00428400 (message 13, HandleStartHoldHands @004284B0:
    /// FROM must be agent-typed, which every message's is here). Only an awake creature (life state 1) not in a vehicle
    /// (movement status 3) that isn't holding already: +0x1278/+0x1398 set, zombie (SetWhetherZombie), CLAC (+0xC18) 14,
    /// animation = gait 0's string (+0x2485), the pointer takes it (PointerAgent::StartHoldingHandsWithSkeletalCreature
    /// @004AB6B0: a creature it held before stops first, FROM the pointer), then event 13 with the message's FROM/P1/P2.</summary>
    public void StartHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2)
    {
        if (!TryGetValue(a.Id, out var b) || !w.Creatures.TryGetValue(a.Id, out var c)) return;
        if (b.HoldingHands || c.Life.State != LifeState.Alive || w.GetMovementStatus(a.Id) == 3) return;
        b.HoldingHands = true;
        c.SetWhetherZombie(true);
        var sa = w.Scripting!.Of(a);
        a.Clac = 14;
        string gait0 = System.Text.Encoding.ASCII.GetString(c.Gaits[0]).Split('\0')[0];
        b.Anim = gait0; b.Skel?.SetAnimation(gait0);
        if (w.Pointer.Held is Agent old && w.Get(C2EWorld.HandId) is Agent hand) StopHoldingHands(old, hand, EngineValue.Zero, EngineValue.Zero);
        if (double.IsNaN(w.Pointer.MouseX)) (w.Pointer.MouseX, w.Pointer.MouseY) = (w.Hand.X, w.Hand.Y);   // the mouse stays where the pointer was
        w.Pointer.Holding = a.Id;
        sa.Execute(13, from, p1, p2);
    }

    /// <summary>SkeletalCreature::StopHoldingHandsWithThePointer @00428680 (vtable +0x18C; message 14, NOHH with OWNR,
    /// or HoldHandsWithThePointer when the pointer holds another): +0x1398/+0x1278/+0x147C cleared, zombie off, the
    /// pointer lets go (@004AB720; it also warps the mouse to itself: input), then event 14 with FROM/P1/P2.</summary>
    public void StopHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2)
    {
        if (!TryGetValue(a.Id, out var b) || !b.HoldingHands) return;
        b.HoldingHands = false; b.AnimHold = false;
        w.Creatures[a.Id].SetWhetherZombie(false);
        w.Pointer.LetGo();
        w.Scripting!.Of(a).Execute(14, from, p1, p2);
    }

    /// <summary>SkeletalCreature::HoldHandsWithThePointer @004281A0, after the pose step while holding: a pointer that
    /// holds another creature (or none) makes this one stop, FROM itself. On a floor (+0xC10, ours not
    /// <see cref="Agent.Moving"/>) the creature walks toward the mouse's world x (App+0xCC through ScreenToWorld: an
    /// integer pixel, ours <see cref="Engine.Pointer.Mouse"/> floored). Within ±30 (80-bit constant 4003f0…) of the down foot +0x147C
    /// holds the animation cursor; else +0x147C is cleared, SetDirection @0042F590 2 (mouse right, or on the foot) or 3,
    /// and Map::ShiftCreatureAlongFloor moves both feet by the gap capped at 5 (DAT_005AC958); slope loci +0x2A4C/+0x2A50
    /// = 0, a swap flips +0x139B, the down foot is stored, UpdatePositionsWithRespectToDownFoot + CommitPositions; no
    /// floor → +0xC10 = 0 and velocity (0, 0) (DAT_0060E0F0); a wall → +0xC14 = the side and event 7, FROM itself.</summary>
    internal void HoldHandsWithThePointer(Agent a)
    {
        if (w.Pointer.Holding != a.Id) { StopHoldingHands(a, a, EngineValue.Zero, EngineValue.Zero); return; }
        if (a.Moving || !TryGetValue(a.Id, out var b) || b.Skel is not Skeleton s) return;
        var c = w.Creatures[a.Id];
        float mx = (float)(int)Math.Floor(w.Pointer.Mouse.x);
        float down = s.DownX;
        if ((double)down - 30.0 <= mx && mx <= (double)down + 30.0) { b.AnimHold = true; return; }
        b.AnimHold = false;
        float d;
        if (down <= mx) { s.Dir = 2; b.Facing = 1; d = mx - down; if (5f < d) d = 5f; }
        else { s.Dir = 3; b.Facing = -1; float t = down - mx; if (5f < t) t = 5f; d = -t; }
        c.State.SlopeUp.Value = 0f; c.State.SlopeDown.Value = 0f;
        var f = w.Map.ShiftAlongFloor(s.DownX, s.DownY, s.UpX, s.UpY, s.Left, s.Right, s.Top, a.Perm, d);
        if (f.Swap) s.RightDown = !s.RightDown;
        s.DownX = f.DownX; s.DownY = f.DownY;
        s.Layout();
        s.Commit();
        a.X = s.Left; a.Y = s.Top; a.W = s.Right - s.Left; a.H = s.Bottom - s.Top;
        if (f.Fall) { a.Moving = true; a.Vx = a.Vy = 0; }
        if (f.Blocked) WallHit(c, f.WallSide);
    }
}
