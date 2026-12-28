namespace Anima.C2E.Vehicles;

/// <summary>The carry relation (Agent+0xB78 / the carrier link, a vehicle's cabin list): pick up and drop (Agent::
/// TryToBePickedUp/TryToBeDropped, Start/StopCarrying and the Vehicle overrides), the built-in messages 4, 5, 13, 14,
/// and the pick-up point and handle (PUPT, PUHL). The agent's own moves and planes stay on the world (Placement.cs).</summary>
public sealed class Carrying(C2EWorld w)
{
    /// <summary>App+0xA4, GAME "engine_creature_pickup_status" (int only; DS's bootstrap sets 3): what the hand's
    /// pickup does to a creature (Creature::HandlePickup @00418C50).</summary>
    public int CreaturePickupStatus;
    /// <summary>The Shift key (InputManager::IsKeyDown(0x10)): the page has no keyboard yet, so never down.</summary>
    public bool ShiftDown;

    /// <summary>Creature::HandlePickup @00418C50 for a message 4 FROM the pointer: status 1 holds hands (vtable +0x138,
    /// HandleStartHoldHands) instead of lifting; 2 and 3 hold hands unless Shift is down; 3 with Shift also holds hands
    /// when the creature is not SelectableByUser. Else the pickup.</summary>
    bool PickupHoldsHands(Agent c) => CreaturePickupStatus switch
    {
        1 => true,
        2 => !ShiftDown,
        3 => !ShiftDown || !w.SelectableByUser(c),
        _ => false,
    };

    /// <summary>A built-in message from the queue (World.BuiltInMessage): Agent::HandleMessage @0048D2D0's 4 (HandlePickup
    /// @0048E200, Creature::HandlePickup @00418C50), 5 (HandleDrop @0048E390) and 13/14 (holding hands).</summary>
    public void ScriptPickup(Agent to, Agent? from, int msg, EngineValue p1, EngineValue p2)
    {
        // Agent::HandleMessage @0048D2D0: 13/14 → vtable +0x138/+0x13C (Agent's @0047AB20 do nothing; SkeletalCreature's
        // HandleStart/StopHoldHands @004284B0/@004286E0)
        if (msg is 13 or 14) { if (to.Kind == Kind.Creature && !to.Garbage) { if (msg == 13) w.StartHoldingHands(to, from, p1, p2); else w.StopHoldingHands(to, from, p1, p2); } return; }
        if (from == null || from.Garbage || to.Garbage) return;
        if (msg == 4) HandlePickup(to, from, p1, p2);
        else if (msg == 5) TryToBeDropped(to, from, p1, p2, false);
    }

    /// <summary>Agent::HandlePickup @0048E200 (FROM an agent → TryToBePickedUp); Creature::HandlePickup @00418C50: from the
    /// pointer under GAME "engine_creature_pickup_status" 1, or 2/3 without Shift, it holds hands instead.</summary>
    bool HandlePickup(Agent to, Agent from, EngineValue p1, EngineValue p2)
    {
        if (to.Kind == Kind.Creature && from.Id == C2EWorld.HandId && PickupHoldsHands(to)) { w.StartHoldingHands(to, from, p1, p2); return false; }
        return TryToBePickedUp(to, from, p1, p2);
    }

    /// <summary>Agent+0xB78, what <paramref name="c"/> carries (one agent; a vehicle's passengers are its cabin list): a
    /// creature's hold, else the agent whose carrier it is.</summary>
    internal long CarryingOf(Agent c) =>
        w.BodyOf(c.Id) is { } b ? b.Held : w.Agents.FirstOrDefault(x => !x.Garbage && x.Carrier == c.Id)?.Id ?? 0;

    /// <summary>GetCarried, secondary vtable +0x6C (HELD, DROP, SetWhetherDead): Agent::GetCarried @0041B320 = +0xB78
    /// (<see cref="CarryingOf"/>); Vehicle::GetCarried @004BC8F0 = a passenger at random, one RandQD1 draw
    /// ((idum >> 17) * count >> 15), none (no draw) with an empty cabin list.</summary>
    public Agent? GetCarried(Agent c)
    {
        if (c.Vehicle is Cabin cc)
            return cc.Passengers.Count == 0 ? null : w.Get(cc.Passengers[w.Rand(0, cc.Passengers.Count - 1)]);
        return w.Get(CarryingOf(c)) is Agent { Garbage: false } a ? a : null;
    }

    /// <summary>RecursiveCarrierTester @0048DCA0: false when <paramref name="by"/> is <paramref name="self"/> or is carried,
    /// directly or further up, by it.</summary>
    bool RecursiveCarrierTester(Agent self, Agent by)
    {
        if (self.Id == by.Id) return false;
        for (var c = by; ;)
        {
            if (w.Get(c.Carrier) is not Agent up || up.Garbage) return true;
            if (up.Id == self.Id) return false;
            c = up;
        }
    }

    /// <summary>Agent::TryToBePickedUp @0048DDD0: the pointer takes what has ATTR 2 (mouseable), a creature what has BHVR 32,
    /// a vehicle anything, others what has ATTR 1 (carryable); vehicles and others not their own carrier
    /// (RecursiveCarrierTester). Not when <paramref name="by"/> carries it already, nor when its CanStartCarrying refuses.
    /// Then the old carrier's StopCarrying and event 5 (122 from a vehicle) FROM it with 0, 0; <paramref name="by"/>'s
    /// StartCarrying; MarkValidPositionNow; event 4 (121 from a vehicle) FROM <paramref name="by"/> with P1/P2.</summary>
    public bool TryToBePickedUp(Agent a, Agent by, EngineValue p1, EngineValue p2)
    {
        if (by.Garbage || a.Garbage) return false;
        bool ok = by.Id == C2EWorld.HandId ? (a.Attr & 2) != 0
                : by.Kind == Kind.Creature ? (a.Bhvr & 32) != 0
                : (by.Vehicle != null || (a.Attr & 1) != 0) && RecursiveCarrierTester(a, by);
        if (!ok || a.Carrier == by.Id) return false;
        if (by.Vehicle is Cabin cab ? !VehicleCanStartCarrying(by, cab, a) : CarryingOf(by) != 0) return false;
        var zero = EngineValue.Of(0);
        if (w.Get(a.Carrier) is Agent old && !old.Garbage)
        {
            StopCarrying(old, a);
            w.AgentEvent(a, C2EWorld.IsVehicle(old) ? 122 : 5, old, zero, zero);
        }
        StartCarrying(by, a);
        C2EWorld.MarkValidPositionNow(a);
        w.Note($"{by.Family} {by.Genus} {by.Species} picks up {w.Describe(a)}");
        w.AgentEvent(a, C2EWorld.IsVehicle(by) ? 121 : 4, by, p1, p2);
        return a.Carrier == by.Id;
    }

    /// <summary>The carrier's StartCarrying (vtable +0x110). Agent::StartCarrying @00492DB0: the carrier link both ways,
    /// movement status 4, velocity 0 (@0060EE78, a static zero), +0xC10 = 0; event 124 on the carrier FROM it; the
    /// pointer (+0xC88 bit 4) also runs the script of its classifier with event 104 FROM it (ExecuteScriptForClassifier).
    /// Then the move to the carrier's pick-up point (MoveToCarrier) and GetPlaneForCarriedAgent (unless -1). Camera
    /// shyness (ChangeCameraShyStatus, vtable +0x20) is presentation (approx). Vehicle::StartCarrying @004BC3D0: <see cref="VehicleStartCarrying"/>.</summary>
    void StartCarrying(Agent by, Agent a)
    {
        if (by.Vehicle is Cabin cab) { VehicleStartCarrying(by, cab, a); return; }
        a.Carrier = by.Id;
        if (w.BodyOf(by.Id) is { } bb) bb.Held = a.Id;
        a.Vx = a.Vy = 0; a.Moving = true;
        MoveToCarrier(by, a);
        int plane = PlaneForCarriedAgent(by);
        if (plane != -1) w.Placement.ChangePhysicalPlane(a, plane);
        var zero = EngineValue.Of(0);
        w.AgentEvent(by, 124, a, zero, zero);
        if (by.Id == C2EWorld.HandId) PointerClassifierEvent(a, 104);
    }

    /// <summary>The pointer runs the script for <paramref name="a"/>'s classifier and event <paramref name="ev"/> (104 pick up,
    /// 105 drop; DS's "DS Pointer scripts.cos" animate the hand), FROM <paramref name="a"/>.</summary>
    void PointerClassifierEvent(Agent a, int ev)
    {
        if (w.Scripting == null || w.Hand.Garbage) return;
        var zero = EngineValue.Zero;
        w.Scripting.Of(w.Hand).ExecuteFor(a.Family, a.Genus, a.Species, ev, a, zero, zero);
    }

    /// <summary>The carrier's StopCarrying (vtable +0x114). Agent::StopCarrying @00492F10: no carrier link, movement status
    /// ATTR 32 ? 2 : 0; event 125 on the carrier FROM it; then the pointer runs its classifier's event 105 FROM it and
    /// gives it the mouse velocity (InputManager::GetMouseVX/VY) if it suffers collisions (ATTR 64) and is autonomous
    /// (status 0), else velocity 0; other carriers set velocity 0. +0xC10 = 0. Vehicle::StopCarrying @004BC6C0:
    /// <see cref="VehicleStopCarrying"/>. The plane goes back to GetNormalPlane(0); camera shyness is presentation (approx).</summary>
    internal void StopCarrying(Agent by, Agent a)
    {
        if (by.Vehicle is Cabin cab) { VehicleStopCarrying(by, cab, a); return; }
        if (w.BodyOf(by.Id) is { } bb && bb.Held == a.Id) bb.Held = 0;
        w.Floaters.StopCarried(a);
        w.Placement.ChangePhysicalPlane(a, a.NormalPlane);         // GetNormalPlane(0) (vtable +0xa4), then +0xa8
        var zero = EngineValue.Of(0);
        w.AgentEvent(by, 125, a, zero, zero);
        if (by.Id == C2EWorld.HandId)
        {
            PointerClassifierEvent(a, 105);
            if ((a.Attr & 64) != 0 && w.GetMovementStatus(a.Id) == 0) (a.Vx, a.Vy) = (PhysicsCore.F(w.Pointer.MouseVx), PhysicsCore.F(w.Pointer.MouseVy));
            else a.Vx = a.Vy = 0;
        }
        else a.Vx = a.Vy = 0;
        a.Moving = true;
    }

    /// <summary>Agent::TryToBeDropped @0048DFF0 (secondary vtable +0x54, no override): false when nobody carries it.
    /// Unforced (message 5): the carrier's CanStopCarrying decides; refused → GoBackToLastClickActionState @00494560
    /// (+0xC1C, the CLIK cycle) and false; else the carrier's StopCarrying, then the vehicle
    /// found takes it (its StartCarrying, no CanStartCarrying test) or, when CanStopCarrying said so, it goes to a safe
    /// place (vtable +0x5C); event 5 (122 from a vehicle) FROM the dropper with P1/P2, and 121 FROM the dropper with 0, 0
    /// when a vehicle took it. Forced (DROP, DPAS, RPAS): StopCarrying, the safe place, event 5/122.</summary>
    public bool TryToBeDropped(Agent a, Agent? dropper, EngineValue p1, EngineValue p2, bool forced)
    {
        if (w.Get(a.Carrier) is not Agent carrier || carrier.Garbage) return false;
        int ev = C2EWorld.IsVehicle(carrier) ? 122 : 5;
        if (forced)
        {
            StopCarrying(carrier, a);
            w.Placement.MoveToSafePlaceGivenCurrentLocation(a);
            w.Note($"{w.Describe(carrier)} drops {w.Describe(a)}");
            w.AgentEvent(a, ev, dropper, p1, p2);
            return true;
        }
        if (!CanStopCarrying(carrier, a, out var vehicle, out bool unsafePlace)) { a.StepBackClickAction(); return false; }
        StopCarrying(carrier, a);
        if (vehicle != null) VehicleStartCarrying(vehicle, vehicle.Vehicle!, a);
        else if (unsafePlace) w.Placement.MoveToSafePlaceGivenCurrentLocation(a);
        w.Note($"{w.Describe(carrier)} drops {w.Describe(a)}{(vehicle != null ? $" into vehicle {vehicle.Family} {vehicle.Genus} {vehicle.Species}" : "")}");
        w.AgentEvent(a, ev, dropper, p1, p2);
        if (vehicle != null) { var zero = EngineValue.Of(0); w.AgentEvent(a, 121, dropper, zero, zero); }
        return true;
    }

    /// <summary>Agent::CanStopCarrying @00492C20 (carrier <paramref name="by"/>): a floating agent (ATTR 32) may always go.
    /// Else the vehicle it could drop into (WhatVehicleCouldIDropInto, not <paramref name="by"/>). The pointer: no vehicle →
    /// only where it is valid (TestRoomSystemLocation); a creature into a floating (status 2) vehicle is refused; other
    /// vehicles take it. Other carriers: a vehicle that is not floating takes it; else it may go, and when its place is not
    /// valid <paramref name="unsafePlace"/> sends it to a safe place.</summary>
    bool CanStopCarrying(Agent by, Agent a, out Agent? vehicle, out bool unsafePlace)
    {
        unsafePlace = false;
        vehicle = null;
        if ((a.Attr & 32) != 0) return true;
        vehicle = WhatVehicleCouldIDropInto(a, by);
        if (by.Id == C2EWorld.HandId)
        {
            if (vehicle == null) return w.Placement.TestRoomSystemLocation(a);
            if (a.Kind == Kind.Creature && w.GetMovementStatus(vehicle.Id) == 2) { vehicle = null; return false; }
            return true;
        }
        if (vehicle != null && w.GetMovementStatus(vehicle.Id) != 2) return true;
        vehicle = null;
        if (w.Placement.TestRoomSystemLocation(a)) return true;
        unsafePlace = true;
        return true;
    }

    /// <summary>AgentManager::WhatVehicleCouldIDropInto @004A0830: of the vehicles with ATTR 8 (greedy cabin) other than the
    /// carrier, in list order, the one with the highest plane for carried agents (a later one wins a tie) whose cabin is at
    /// least 2 px wider and taller than the agent (x87: (x + w) − x unrounded, (y + h) rounded to float, − y) and holds the
    /// agent's centre strictly inside.</summary>
    Agent? WhatVehicleCouldIDropInto(Agent a, Agent carrier)
    {
        float x = (float)a.X, y = (float)a.Y, w0 = (float)a.W, h = (float)a.H;
        float aw = (float)((double)w0 + x - x), ah = (float)((double)(float)((double)h + y) - y);
        float cx = (float)a.CentreX, cy = (float)a.CentreY;
        Agent? best = null;
        int bestPlane = 0;
        var agents = w.Agents;
        for (int i = agents.Count - 1; i >= 0; i--)       // ourAgentList (@0060F734), newest first
        {
            var v = agents[i];
            if (v.Garbage || v.Vehicle is not Cabin c || v.Id == carrier.Id) continue;
            int plane = CabinPlane(v, c);                  // Vehicle::GetPlaneForCarriedAgent @004BC8E0: GetCabinPlane @004BBCE0 = GetPlane(0) + CABP (+0xCE0)
            if ((uint)plane < (uint)bestPlane || (v.Attr & 8) == 0) continue;
            float vx = (float)v.X, vy = (float)v.Y;
            float t = c.Top + vy, l = c.Left + vx, r = c.Right + vx, b = c.Bottom + vy;
            if (!((double)r - l - 2.0 >= aw && (double)b - t - 2.0 >= ah && cx > l && cx < r && cy > t && cy < b)) continue;
            best = v; bestPlane = plane;
        }
        return best;
    }

    /// <summary>Vehicle::CanStartCarrying @004BC330: refused when the cabin is full (CABW) or the agent is not at least
    /// 1 px smaller than the cabin each way.</summary>
    static bool VehicleCanStartCarrying(Agent v, Cabin c, Agent to) =>
        to.Id != C2EWorld.HandId && !(c.Capacity != 0 && c.Passengers.Count == c.Capacity)
        && (float)to.W < c.Right - c.Left - 1f && (float)to.H < c.Bottom - c.Top - 1f;

    /// <summary>Vehicle::StartCarrying @004BC3D0: the carrier link, a passenger (status 3), velocity 0, +0xC10 = 0; moved
    /// into the cabin when not inside it with a 1 px margin: centred on the cabin floor when its centre is outside, else
    /// clamped; the passenger plane; event 124 on the vehicle FROM it. Camera shyness is presentation (approx). A creature passenger
    /// then falls onto the cabin floor (<see cref="C2EWorld.FallInCabin"/>) and walks on it (<see cref="Skeleton.FeetInRect"/>).</summary>
    void VehicleStartCarrying(Agent v, Cabin c, Agent to)
    {
        to.Carrier = v.Id;
        c.Passengers.Add(to.Id);
        to.Vx = to.Vy = 0; to.Moving = true;
        float l = (float)v.X + c.Left, r = (float)v.X + c.Right, t = (float)v.Y + c.Top, b = (float)v.Y + c.Bottom;
        float x0 = (float)to.X, y0 = (float)to.Y, x1 = (float)(to.X + to.W), y1 = (float)(to.Y + to.H);
        if (x0 < l + 1f || r - 1f < x1 || y0 < t + 1f || b - 1f < y1)
        {
            float cx = (float)to.CentreX, cy = (float)to.CentreY, nx, ny;
            if (cx <= l || r <= cx || cy <= t || b <= cy) { nx = (r - l - (x1 - x0)) * 0.5f + l; ny = b - 1f - (y1 - y0); }
            else
            {
                nx = x0 < l + 1f ? l + 1f : r - 1f < x1 ? r - 1f - (x1 - x0) : x0;
                ny = y0 < t + 1f ? t + 1f : b - 1f < y1 ? b - 1f - (y1 - y0) : y0;
            }
            w.Placement.CarriedMoveTo(to, nx, ny);      // the passenger's MoveTo (vtable +0x3c): a creature's skeleton moves too
        }
        // then GetPlaneForCarriedAgent (vtable +0x74, the cabin plane; never -1 here), + the new passenger's index when
        // CABW (+0xCE4) is set, through the passenger's ChangePhysicalPlane (+0xa8) (@004BC649)
        w.Placement.ChangePhysicalPlane(to, CabinPlane(v, c) + (c.Capacity != 0 ? c.Passengers.Count - 1 : 0));
        w.Note($"vehicle {v.Family} {v.Genus} {v.Species} takes {w.Describe(to)}");
        var zero = EngineValue.Of(0);
        w.AgentEvent(v, 124, to, zero, zero);
    }

    /// <summary>Vehicle::StopCarrying @004BC6C0: out of the passenger list, movement status ATTR 32 ? 2 : 0; it keeps its
    /// velocity plus the vehicle's when it suffers collisions (ATTR 64) and is autonomous (status 0), else velocity 0
    /// (@0060F9C8, a static zero); +0xC10 = 0; event 125 on the vehicle FROM it. Plane reset as Agent's; camera shyness is presentation (approx).</summary>
    void VehicleStopCarrying(Agent v, Cabin c, Agent a)
    {
        c.Passengers.Remove(a.Id);
        w.Floaters.StopCarried(a);
        w.Placement.ChangePhysicalPlane(a, a.NormalPlane);         // Vehicle::StopCarrying @004BC6C0: GetNormalPlane(0), +0xa8
        if ((a.Attr & 64) != 0 && w.GetMovementStatus(a.Id) == 0) { a.Vx = PhysicsCore.F(v.Vx + a.Vx); a.Vy = PhysicsCore.F(v.Vy + a.Vy); }
        else a.Vx = a.Vy = 0;
        a.Moving = true;
        var zero = EngineValue.Of(0);
        w.AgentEvent(v, 125, a, zero, zero);
    }

    /// <summary>Vehicle::DropPassenger @004BC060 (DPAS, RPAS): TryToBeDropped(vehicle, 0, 0, true) @0048DFF0 on the agent;
    /// no test that <paramref name="v"/> carries it (false when nobody does).</summary>
    public void DropPassenger(Agent v, Agent a)
    {
        TryToBeDropped(a, v, EngineValue.Of(0), EngineValue.Of(0), true);
    }

    /// <summary>Agent::HandleMovementWhenCarried @004909F0, first in the carried agent's own update
    /// (Agent::Update's movement): it snaps to where its carrier is now, so a carrier that updates later
    /// this tick (an older agent) leaves it one tick behind, as in DS. Vehicles move their passengers
    /// themselves (ShiftPassengers).</summary>
    internal void FollowCarrier(Agent a)
    {
        if (a.Carrier == 0 || w.Get(a.Carrier) is not Agent h || h.Vehicle != null) return;
        MoveToCarrier(h, a);
    }

    /// <summary>The carrier's pick-up point (vtable +0x70) minus the carried agent's handle (+0x78), then the carried
    /// agent's MoveTo (+0x3c): HandleMovementWhenCarried @004909F0 and StartCarrying @00492DB0, both with pose -1.</summary>
    void MoveToCarrier(Agent h, Agent a)
    {
        var off = PickedUpOffset(a, -1);
        var pt = PickUpPoint(h, -1, false);
        w.Placement.CarriedMoveTo(a, pt.x - off.x, pt.y - off.y);
    }

    /// <summary>GetMapCoordOfWhereIPickUpAgentsFrom (vtable +0x70; PUPT's r-value with <paramref name="relative"/>).
    /// SkeletalCreature @0042B760: extreme point 4 (+0x13EC, the right hand), relative = minus the position. Agent
    /// @0048EBE0: the position (relative: 0) plus the PUPT point of <paramref name="pose"/> (-1 = current) if set.</summary>
    public (float x, float y) PickUpPoint(Agent h, int pose, bool relative)
    {
        if (h.Kind == Kind.Creature && w.BodyOf(h.Id) is { HasSkeleton: true } b)
        {
            var hp = b.PickUpPoint;
            return relative ? (hp.x - (float)h.X, hp.y - (float)h.Y) : hp;
        }
        float x = relative ? 0f : (float)h.X, y = relative ? 0f : (float)h.Y;
        if (h.PointAt(h.PickupPoints, pose) is { } p) { x += p.X; y += p.Y; }
        return (x, y);
    }

    /// <summary>GetMyOffsetOfWhereIAmPickedUpFrom (vtable +0x78; PUHL's r-value). SkeletalCreature @0042B7C0: (head
    /// press point x (+0x13CC) − x, 0). Agent @0048ECB0: the PUHL point of <paramref name="pose"/> if set, else
    /// (width × 0.5, height × 0.25) (x87, stored as float).</summary>
    public (float x, float y) PickedUpOffset(Agent a, int pose)
    {
        if (a.Kind == Kind.Creature && w.BodyOf(a.Id) is { HasSkeleton: true } b)
            return (b.PressX - (float)a.X, 0f);
        if (a.PointAt(a.HandlePoints, pose) is { } p) return (p.X, p.Y);
        return ((float)((float)a.W * 0.5), (float)((float)a.H * 0.25));
    }

    /// <summary>GetPlaneForCarriedAgent (vtable +0x74): Agent @0048ED90 = +0xB44's plane − 1, and only a SimpleAgent
    /// (and the pointer) sets +0xB44, so a compound agent or creature carrier gives -1 (no change); PointerAgent
    /// @004AADF0 = its plane − 100. (Vehicles: VehicleStartCarrying.)</summary>
    internal int PlaneForCarriedAgent(Agent h) =>
        w.IsPointer(h) ? h.Plane - 100 : h.Simple ? h.Plane - 1 : -1;

    /// <summary>Vehicle::GetPlaneForCarriedAgent @004BC8E0 = GetCabinPlane @004BBCE0: GetPlane(0) + CABP (+0xCE0).</summary>
    internal static int CabinPlane(Agent v, Cabin c) => v.Plane + c.Plane;
}
