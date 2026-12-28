
namespace Anima.C2E.World;

/// <summary>An agent's own moves and planes (the virtual MoveTo/MoveBy, ChangePhysicalPlane, the safe place, the room
/// system test, the bounding-box check). Who carries what is <see cref="Engine.Carrying"/>; the small agent tests
/// (IsVehicle, IsPointer, ...) stay on the world.</summary>
public sealed class Placement(C2EWorld w)
{
    /// <summary>Agent::TestCurrentLocation (vtable +0x4C, Agent @00490220 = TestMoveTo at its position, unforced); set by
    /// the CAOS host.</summary>
    public Func<Agent, bool>? TestCurrentLocation;

    /// <summary>Agent::Update @0048F260 after HandleCA: GetWidth/GetHeight (+0xC60/+0xC64, set from part 0's frame by
    /// SimpleAgent::Update / CompoundAgent::OwnUpdate) against last tick's (+0xC58/+0xC5C). With a valid position, ATTR 64,
    /// movement status 0 (+0xB6C), both old sizes &gt; 0, not a creature, a changed size and a failing location test:
    /// HandleRunError("invalid map error"). The sizes are stored either way.</summary>
    internal void CheckSizeChange(Agent a)
    {
        float wd = (float)a.W, h = (float)a.H;
        if (!a.InvalidPosition && (a.Attr & 64) != 0 && w.GetMovementStatus(a.Id) == 0 && a.LastW > 0f && a.LastH > 0f
            && a.Kind != Kind.Creature && (wd != a.LastW || h != a.LastH) && TestCurrentLocation?.Invoke(a) == false)
            a.Script?.RunError(0,
                $"Agent::Update\nInvalid map position due to bounding box change...\nBounding box before:\t{(int)Math.Round(a.LastW)} x {(int)Math.Round(a.LastH)}\nBounding box now:\t\t{(int)Math.Round(wd)} x {(int)Math.Round(h)}");
            // (live 2026-12-04: DS's dialog for agent_help.c16 30x20 → 250x300 at TMVT 0; it fires once, the sizes are stored)
        a.LastW = wd; a.LastH = h;
    }

    /// <summary>Agent::TestRoomSystemLocation @00490240 (vtable +0x50): an agent that does not suffer collisions (ATTR 64)
    /// passes; else Map::IsAgentLocationValidInRoomSystem at its core box and PERM. SkeletalCreature's @00428D80:
    /// IsCreatureLocationValidInRoomSystem of its feet (+0x13D4, +0x13DC) and top (+0x13C4).</summary>
    internal bool TestRoomSystemLocation(Agent a)
    {
        if ((a.Attr & 64) == 0) return true;
        if (a.Kind == Kind.Creature)
        {
            if (w.BodyOf(a.Id) is not { HasSkeleton: true } b) return true;
            return b.LocationValid(w.Map, a.Perm);
        }
        var (cx, cy, cw, ch) = a.CoreRect((float)a.X, (float)a.Y);
        return w.Map.IsAgentLocationValid(cx, cy, cw, ch, a.Perm);
    }

    /// <summary>MoveToSafePlaceGivenCurrentLocation (vtable +0x5C). Agent's @0048CDA0: Map::FindSafeAgentLocation from its
    /// core box and PERM, found → MoveTo. SkeletalCreature's @00428990: no body yet (+0x1358) → nothing; else
    /// Map::FindSafeCreatureLocation @0050F950 of its feet, top and down leg (+0x139B), found → the down foot, layout,
    /// commit, +0xC10 = 0.</summary>
    internal void MoveToSafePlaceGivenCurrentLocation(Agent a)
    {
        if (a.Kind == Kind.Creature)
        {
            if (w.BodyOf(a.Id) is not { HasSkeleton: true } b) return;
            if (!b.MoveToSafePlaceGivenCurrentLocation(w.Map, a.Perm)) return;
            var s = b.Box;
            double dx = s.Left - a.X, dy = s.Top - a.Y;
            (a.X, a.Y, a.W, a.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
            ShiftPassengers(a, dx, dy);
            a.Moving = true;
            return;
        }
        var (kx, ky, kw, kh) = a.CoreRect((float)a.X, (float)a.Y);
        if (!w.Map.FindSafeAgentLocation(kx, ky, kw, kh, a.Perm, out float sx, out float sy)) return;
        sx -= a.CoreB; sy -= a.CoreA;                                // MoveCoreTo: the result minus the core offsets
        double mx = sx - a.X, my = sy - a.Y;
        (a.X, a.Y) = (sx, sy);
        ShiftPassengers(a, mx, my);
    }

    /// <summary>Vehicle::MoveTo @004BC200 → ShiftPassengers @004BC280: when the vehicle moved, each passenger's MoveBy
    /// (vtable +0x38) by the same amount.</summary>
    public void ShiftPassengers(Agent v, double dx, double dy)
    {
        if (v.Vehicle is not Cabin c || dx == 0 && dy == 0) return;
        foreach (long id in c.Passengers.ToArray())
            if (w.Get(id) is Agent p) MoveBy(p, (float)dx, (float)dy);
    }

    /// <summary>The virtual MoveBy (vtable +0x38): MVBY, and a vehicle shifting its passengers. SkeletalCreature::MoveBy
    /// @00428C00: the down foot moves, the skeleton is laid out and committed, +0xC10 = 0 (it falls, e.g. onto the cabin
    /// floor again). Agent::MoveBy @004901A0: floating (status 2) → FloatTo @004937A0 of FloatRelativeToWorld(float
    /// position) + (dx, dy) (float adds); else the virtual MoveTo(x + dx, y + dy), a vehicle shifting its own passengers.
    /// Neither marks the valid position.</summary>
    public void MoveBy(Agent p, float dx, float dy)
    {
        if (p.Kind == Kind.Creature && w.BodyOf(p.Id) is { HasSkeleton: true } b)
        {
            b.MoveBy(dx, dy);
            var s = b.Box;
            (p.X, p.Y, p.W, p.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
            p.Moving = true;
            return;
        }
        if (w.GetMovementStatus(p.Id) == 2)
        {
            var (wx, wy) = w.Floaters.FloatRelativeToWorld(p, p.FloatX, p.FloatY);
            (p.FloatX, p.FloatY) = w.Floaters.WorldToFloatRelative(p, wx + dx, wy + dy);
            w.Floaters.CameraPositionNotify(p);
            return;
        }
        double x = p.X, y = p.Y;
        (p.X, p.Y) = ((float)(dx + (float)p.X), (float)(dy + (float)p.Y));
        ShiftPassengers(p, p.X - x, p.Y - y);
    }

    /// <summary>The carried agent's MoveTo: SkeletalCreature::MoveTo @00428B00 (the skeleton's box top left to (x, y),
    /// +0xC10 = 0), else the position (Simple/Compound/PointerAgent::MoveTo).</summary>
    internal void CarriedMoveTo(Agent a, float x, float y)
    {
        if (a.Kind == Kind.Creature && w.BodyOf(a.Id) is { HasSkeleton: true } b)
        {
            b.MoveTo(x, y);
            var s = b.Box;
            (a.X, a.Y, a.W, a.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
            a.Moving = true;
            return;
        }
        (a.X, a.Y) = (x, y);
    }

    /// <summary>SkeletalCreature::UpdatePlotOrder @0042A900, run by UpdateSkeleton (each pose step) and
    /// ChangePhysicalPlane: what the creature carries gets the body's plane (it is drawn between the parts).</summary>
    internal void PlotCarried(Agent a)
    {
        if (w.BodyOf(a.Id) is { } b && w.Get(b.Held) is Agent h && h.Carrier == a.Id) ChangePhysicalPlane(h, a.Plane);
    }

    /// <summary>ChangePhysicalPlane (vtable +0xa8): the agent's plane; SimpleAgent @004B4840 (also the pointer's) then
    /// re-planes what it carries (+0xB78) with its own GetPlaneForCarriedAgent, without a -1 test (Compound @004A59C0
    /// don't; SkeletalCreature @0042BE10 redoes its plot order, <see cref="PlotCarried"/>).</summary>
    public void ChangePhysicalPlane(Agent a, int plane)
    {
        a.Plane = plane;
        if (a.Kind == Kind.Creature)
        {
            w.BodyOf(a.Id)?.Plot();
            PlotCarried(a);
        }
        if (a.Vehicle is Cabin cab)                // Vehicle::ChangePhysicalPlane @004BBBE0: each passenger to the
        {                                                 // cabin plane, + its index when CABW (+0xCE4) is set
            for (int i = 0; i < cab.Passengers.Count; i++)
                if (w.Get(cab.Passengers[i]) is Agent p) ChangePhysicalPlane(p, Carrying.CabinPlane(a, cab) + (cab.Capacity != 0 ? i : 0));
            return;
        }
        if ((a.Simple || w.IsPointer(a)) && w.Carrying.CarryingOf(a) is long c && c != 0 && w.Get(c) is Agent ca)
            ChangePhysicalPlane(ca, w.Carrying.PlaneForCarriedAgent(a));
    }
}
