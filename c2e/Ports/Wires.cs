
namespace Anima.C2E.Ports;

/// <summary>The hand wires ports:PointerAgent::ScanInputEvents @004ABED0, the dragged wire in
/// PointerAgent::Update @004AB810 and the wires Agent::HandleConnections @0048EE20 draws. The pointer's state is not
/// saved.</summary>
public sealed class Wires(C2EWorld w)
{
    /// <summary>App +0x140: a port line longer than this is drawn red.</summary>
    const float PortWarnDistance = 600f;

    /// <summary>PointerAgent +0xCC8, +0xCCC, +0xCD0, +0xCD4, +0xCD8.</summary>
    bool _wiring;
    InputPort? _pendingIn;
    OutputPort? _pendingOut;
    Port? _dragged;
    long _wireAgent;

    /// <summary>The hand is dragging a wire.</summary>
    public bool Active => _wiring;

    /// <summary>This tick's port lines: DS draws them on the input's owner (the dragged one on the pointer) and redraws
    /// them every tick. Display only.</summary>
    public readonly List<DrawnLine> Lines = new();

    public void PointerWireEvent(int ev)
    {
        if (w.Scripting == null) return;
        w.Scripting.Of(w.Hand).Execute(ev, w.Hand, EngineValue.Zero, EngineValue.Zero);
    }

    void EndWiring()
    {
        (_wiring, _pendingIn, _pendingOut, _dragged, _wireAgent) = (false, null, null, null, 0);
    }

    void DragWire(InputPort? input, OutputPort? output, long agent)
    {
        (_wiring, _pendingIn, _pendingOut, _wireAgent) = (true, input, output, agent);
        _dragged = (Port?)input ?? output;
    }

    /// <summary>Agent::IsPointOverPort @0048CEC0: within 10 on both axes; inputs by index first, then outputs.</summary>
    public static Port? PortAt(Agent a, double px, double py)
    {
        if (a.Ports is not { } pb) return null;
        bool Hit(Port? p) => p != null && Math.Abs((float)(p.X + a.X) - px) <= 10 && Math.Abs((float)(p.Y + a.Y) - py) <= 10;
        return (Port?)pb.Inputs.FirstOrDefault(Hit) ?? pb.Outputs.FirstOrDefault(Hit);
    }

    /// <summary>A left click on a port of <paramref name="a"/>: connects, picks a wire up or refuses (114).</summary>
    public string PortClick(Agent a, Port port)
    {
        string Refuse() { PointerWireEvent(114); return "refused"; }
        string Join(InputPort i, OutputPort o)
        {
            if (i.Owner == o.Owner || !w.PortConnectionValid(i, o)) return Refuse();
            i.Connect(o);
            EndWiring();
            PointerWireEvent(111);
            return "connected";
        }
        string did;
        if (port is InputPort input)
        {
            if (_pendingIn != null || (_pendingOut != null && _pendingOut.Owner == input.Owner)) did = Refuse();
            else if (input.From == null)
            {
                if (_pendingOut != null) did = Join(input, _pendingOut);
                else { DragWire(input, null, a.Id); PointerWireEvent(110); did = "wire picked up"; }
            }
            else if (_wiring) did = Refuse();
            else
            {
                var old = input.From;
                input.Disconnect();
                DragWire(null, old, a.Id);
                PointerWireEvent(112);
                PointerWireEvent(110);
                did = "unplugged";
            }
        }
        else
        {
            var output = (OutputPort)port;
            if (_pendingOut != null) did = Refuse();
            else if (_pendingIn != null) did = Join(_pendingIn, output);
            else { DragWire(null, output, a.Id); PointerWireEvent(110); did = "wire picked up"; }
        }
        return $"agent {a.Id} port \"{port.Name}\" {did}";
    }

    /// <summary>The right button's two port cases: put the wire down (113), or unplug a connected input (112).</summary>
    public bool PortRightClick()
    {
        if (_wiring) { EndWiring(); PointerWireEvent(113); return true; }
        if (w.Carrying.CarryingOf(w.Hand) != 0) return false;
        var (px, py) = w.Pointer.Hotspot;
        if (w.Hits.WhatAmIOver(px, py, null) is not { } a || PortAt(a, px, py) is not InputPort { From: not null } input) return false;
        input.Disconnect();
        PointerWireEvent(112);
        return true;
    }

    /// <summary>The dragged wire, each tick after the pointer's move: it snaps (113) over 805 from the hand, or when the
    /// pointer's wire agent or the port's owner is gone (ours also when the port was zapped or replaced, where DS would
    /// keep a dangling pointer).</summary>
    public void UpdateDraggedWire()
    {
        if (!_wiring || _dragged is not { } port) return;
        var owner = w.Get(port.Owner);
        bool there = owner?.Ports is { } pb && (port is InputPort i ? pb.Inputs.Contains(i) : pb.Outputs.Contains((OutputPort)port));
        var (hx, hy) = w.Pointer.Hotspot;
        float dx = 0, dy = 0;
        if (there) { dx = (float)(port.X + owner!.X) - (float)hx; dy = (float)(port.Y + owner.Y) - (float)hy; }
        float snap = C2EWorld.PortSnapDistance + 5, square = dx * dx + dy * dy;
        if (w.Get(_wireAgent) == null || !there || square > snap * snap) { EndWiring(); PointerWireEvent(113); return; }
        bool far = square > PortWarnDistance * PortWarnDistance;
        AddPortWire(hx, hy, port.X + owner!.X, port.Y + owner.Y, 255, far ? 0 : 255, far ? 0 : 255, w.Hand);
        w.Hand.PortPhase = (port == _pendingIn ? w.Hand.PortPhase - 1 : w.Hand.PortPhase + 1) & 7;
    }

    /// <summary>A live connection, output → input so the dashes run that way: redder over 600, brighter while the input's
    /// signal countdown runs.</summary>
    public void DrawConnection(Agent a, InputPort input, OutputPort output, Agent from)
    {
        double x1 = output.X + from.X, y1 = output.Y + from.Y, x2 = input.X + a.X, y2 = input.Y + a.Y;
        double dx = x2 - x1, dy = y2 - y1;
        int cd = input.Countdown;
        bool far = dx * dx + dy * dy > PortWarnDistance * PortWarnDistance;
        int r = far ? cd / 2 + 155 : cd + 55, gb = far ? 0 : cd / 2 + 155;
        AddPortWire(x1, y1, x2, y2, r, gb, gb, a);
        a.PortPhase = (a.PortPhase - 1) & 7;
    }

    // approx: at the plane of LINE; the MainCamera line's own plane in DS is not checked
    void AddPortWire(double x1, double y1, double x2, double y2, int r, int g, int b, Agent phaseOf) =>
        Lines.Add(new DrawnLine((int)Math.Round(x1), (int)Math.Round(y1), (int)Math.Round(x2), (int)Math.Round(y2),
            (byte)r, (byte)g, (byte)b, 4, 4, w.Lines.Plane, 0, (byte)phaseOf.PortPhase));
}
