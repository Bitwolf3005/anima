namespace Anima.C2E.Cameras;

/// <summary>Floating agents (FLTO, FREL, ATTR 32): positions kept relative to the main camera or a FREL agent; the
/// camera's floating list order (<see cref="Agent.FloatSeq"/>).</summary>
public sealed class Floaters(C2EWorld w)
{
    /// <summary>The last <see cref="Agent.FloatSeq"/> handed out (saved).</summary>
    public long NextSeq;

    /// <summary>Agent::SetMovementStatus @004936E0 between 0 and 2 (an agent nobody carries): on becoming floating the
    /// float-relative position is its position through WorldToFloatRelative (the camera's floating list is display).</summary>
    public void Set(Agent a, bool on)
    {
        if (a.Floating == on) return;
        a.Floating = on;
        if (on)
        {
            (a.FloatX, a.FloatY) = WorldToFloatRelative(a, (float)a.X, (float)a.Y);
            a.FloatSeq = ++NextSeq;                 // Camera::AddFloatingThing @0057B5D0: push_back
        }
    }

    /// <summary>Agent::StopCarrying @00492F10 / Vehicle::StopCarrying @004BC6C0 on the carried agent: no carrier, and
    /// SetMovementStatus(ATTR 32 ? 2 : 0) from status 3/4 (so a float position is taken afresh).</summary>
    internal void StopCarried(Agent a)
    {
        a.Carrier = 0;
        a.Floating = false;
        Set(a, (a.Attr & 32) != 0);
    }

    /// <summary>The origin float positions are relative to: Agent::WorldToFloatRelative @004949B0 /
    /// FloatRelativeToWorld @00494A00 use the FREL agent (+0xBDC) when valid, else the main camera
    /// (Camera::WorldToScreen @0057C730 / ScreenToWorld @0057C6B0: ∓ the int view position +0x34/+0x38 as floats;
    /// the save's view position, ds-start's floaters check out). No camera: (0, 0).</summary>
    public (float X, float Y) Origin(Agent a)
    {
        if (a.Script != null && a.FloatWith != 0 && w.Get(a.FloatWith) is { Garbage: false } rel) return ((float)rel.X, (float)rel.Y);
        return w.Cameras.Rect is { } c ? (c[0], c[1]) : (0f, 0f);
    }
    public (float X, float Y) WorldToFloatRelative(Agent a, float x, float y)
    {
        var o = Origin(a);
        return (x - o.X, y - o.Y);
    }
    public (float X, float Y) FloatRelativeToWorld(Agent a, float x, float y)
    {
        var o = Origin(a);
        return (o.X + x, o.Y + y);
    }

    /// <summary>Agent::HandleMovementWhenFloating @004906B0: Map::MoveAgentInsideRoomSystem with physics false and perm 0
    /// on the float position (+0xBD4) and the velocity (+0xBB8), i.e. PhysicsCore.Move's no-collision, no-physics branch
    /// (x + vx, vy + y); then CameraPositionNotify @00493750 (vtable +0xB0): the float position back to the world and
    /// the virtual MoveTo there (FloatTo @004937A0 ends the same way). A creature has no override of +0x100: its
    /// MoveTo is SkeletalCreature::MoveTo @00428B00 (the skeleton's box, +0xC10 = 0), and SkeletalCreature::Update
    /// takes no pose step under status 2.</summary>
    public void Move(Agent a)
    {
        (a.FloatX, a.FloatY) = ((float)PhysicsCore.F(a.FloatX + a.Vx), (float)PhysicsCore.F(a.Vy + a.FloatY));
        CameraPositionNotify(a);
    }
    public void CameraPositionNotify(Agent a)
    {
        var (x, y) = FloatRelativeToWorld(a, a.FloatX, a.FloatY);
        if (a.Kind == Kind.Creature && w.BodyOf(a.Id) is { HasSkeleton: true })
        {
            w.Placement.CarriedMoveTo(a, (float)x, (float)y);
            return;
        }
        double dx = x - a.X, dy = y - a.Y;
        (a.X, a.Y) = (x, y);
        w.Placement.ShiftPassengers(a, dx, dy);                  // Vehicle::MoveTo @004BC200
    }
}
