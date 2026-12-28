using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;
namespace Anima.C2E.Input;

/// <summary>The pointer's own state (PointerAgent's fields past the SimpleAgent): the mouse it follows, its hotspot,
/// hover state, PURE/MOUS flags, name and the creature holding hands with it. The pointer agent itself is
/// <see cref="C2EWorld.Hand"/>; what it does each tick stays on the world (C2EWorld.Hand.cs).</summary>
public sealed class Pointer(C2EWorld w)
{
    /// <summary>The mouse's world position (App+0xCC/+0xD0 through ScreenToWorld): the page's last
    /// <see cref="Move"/>, NaN until then (the hand's place). The pointer follows it except while
    /// holding hands. Saved since version 31.</summary>
    public double MouseX = double.NaN, MouseY = double.NaN;
    public (double x, double y) Mouse => double.IsNaN(MouseX) ? (w.Hand.X, w.Hand.Y) : (MouseX, MouseY);

    /// <summary>PointerAgent +0xCC0/+0xCC4: the hotspot, relative to the pointer's position. AgentManager::CreatePointer
    /// @0049F3D0 parses the catalogue's "Pointer Information" second string ("2 2" in DS) as two ints; the save keeps
    /// it (PointerAgent::Write). Saved since version 41.</summary>
    public float HotX = 2f, HotY = 2f;

    /// <summary>The pointer's hotspot in the world: position + hotspot (float), as Agent::IsTouching @0048E8C0,
    /// UIPart::GetHotSpot @004B4A10, ScanInputEvents @004ABED0 and FindSkeletalCreature @004AD070 take it.</summary>
    public (double x, double y) Hotspot => ((float)(w.Hand.X + HotX), (float)(w.Hand.Y + HotY));

    /// <summary>PointerAgent +0xCE6 (ushort): the last hover state event 117 told the pointer's script (0 none,
    /// 1 over a thigh, 2 above the head's centre). Saved (PointerAgent::Write; ours since version 41).</summary>
    public int Hover;
    /// <summary>PointerAgent +0xCE4, whether the pointer scans input events itself (PURE 1 clears it; saved). We have no
    /// real input, so only PURE reads it.</summary>
    public bool ScanInput = true;
    /// <summary>PointerAgent +0xCC9 (MOUS, DefineMouseClicks @004AD3C0; saved): 1 the right button clicks like the left,
    /// 2 the left picks up and drops like the right.</summary>
    public byte MouseClicks;
    /// <summary>PointerAgent +0xCE8, the pointer's name (CAOS HAND; PointerAgent::GetName @00438A80, saved by PointerAgent::Write).
    /// Creatures learn it as their noun for the pointer's category (SensoryFaculty, VOCB); set it through
    /// <see cref="SetName"/>.</summary>
    public string Name = "hand";

    /// <summary>PointerAgent +0xCDC/+0xCE0: the creature holding hands with the pointer (0: none). HHLD
    /// (GetHandHeldSkeletalCreature @0042F710) reads it; a killed creature's handle is invalid (PointerAgent::Update
    /// @004AB810 then clears the pair).</summary>
    public long Holding;

    /// <summary>The live creature holding hands with the pointer, or null (HHLD).</summary>
    public Agent? Held => Holding != 0 && w.Get(Holding) is { Garbage: false } a ? a : null;

    /// <summary>PointerAgent::StopHoldingHandsWithSkeletalCreature @004AB720: the pair cleared, then the OS mouse warped
    /// to the pointer's image position (EntityImage +8/+0xC, whole pixels), so the pointer stays where it let go.</summary>
    public void LetGo()
    {
        Holding = 0;
        (MouseX, MouseY) = (Math.Round(w.Hand.X), Math.Round(w.Hand.Y));
    }

    /// <summary>Moves the hand; whatever it carries follows at the end of the next tick.</summary>
    public void Move(double x, double y)
    {
        var h = w.Hand;
        MouseX = Math.Clamp(x, w.MinX, w.Width);
        MouseY = Math.Clamp(y, w.MinY, w.FloorY);
        if (Held == null) { h.X = MouseX; h.Y = MouseY; }    // holding hands, the pointer stays at the creature's hand
    }

    /// <summary>The hand's left button goes down (PointerAgent::ScanInputEvents @004ABED0). Holding hands, it does
    /// nothing (+0xCDC). Else:
    /// 1. the agent under the hotspot (<see cref="WhatAmIOver"/>), unless the hand carries something, gets UI mouse
    ///    down (92); a compound agent passes it to its parts, and each PAT: BUTT part the hotspot is over sends its
    ///    message with _p1_ = the part number, _p2_ 0 (UIButton::HandleUI @004B4EC0, IsOver @004B4CD0);
    /// 2. the click action: a creature's SkeletalCreature::ClickAction at the rounded pointer position (head 0,
    ///    thigh 2; CLAC 13/14 as is); another Activateable (ATTR 4) agent's CLAC, -1 over a button
    ///    (CompoundAgent::ClickAction @004A5A50). Actions 0 1 2 4 5 run, on the pointer, the agent's classifier's
    ///    event 101..105 FROM the agent (DS's 4 0 0 101/103 send the pat or slap themselves). The action is then
    ///    sent as a message, except a creature's 0 and 2.
    /// Nothing under it: the pointer's event 116. The engine asks the agent the hand touches (Agent::IsTouching);
    /// here it is the same agent. DS sends _p1_ _p2_ = the hotspot from the agent as floats, here 0.
    /// A port under the hotspot takes the click (<see cref="PortClick"/>); while wiring, anything else refuses. Returns what it did, or null.</summary>
    public string? LeftClick()
    {
        if (Held != null) return null;
        var h = w.Hand;
        var (px, py) = Hotspot;
        double hx = Math.Round(px), hy = Math.Round(py);     // ROUND(float): to nearest, ties even
        var carried = w.Get(w.Carrying.CarryingOf(h));
        var a = w.Hits.WhatAmIOver(px, py, carried);
        if (a != null && carried == null && Wires.PortAt(a, px, py) is { } port) return w.Wires.PortClick(a, port);
        if (a != null && w.Wires.Active) { w.Wires.PointerWireEvent(114); return "refused"; }
        if (a == null)
        {
            if (carried == null && w.Scripting != null) w.Scripting.Of(h).Execute(116, h, EngineValue.Zero, EngineValue.Zero);
            return null;
        }
        var sent = new List<string>();
        if (carried == null) { w.Message(a.Id, 92, C2EWorld.HandId); sent.Add("ui 92"); }   // P1 = P2 = 0; buttons answer in UiButtons
        if (a.Kind != Kind.Creature && a.Scripted && a.Script != null)
            foreach (var (id, p) in a.Parts.OrderBy(kv => kv.Key))
                if (p.ButtonMessage >= 0 && w.Hits.PartHit(a, p, hx, hy, p.ButtonPixel)) sent.Add($"button {id}: {p.ButtonMessage}");
        int action = a.Clac;                      // CLAC: 0 activate 1, 1 activate 2, 2 deactivate, -1 none
        if (a.Kind == Kind.Creature)
        {
            if (action is not (13 or 14))
                action = w.Bodies.TryGetValue(a.Id, out var b) && b.Skel is Skeleton s
                    ? s.ClickAction((float)Math.Round(h.X), (float)Math.Round(h.Y)) : int.MaxValue;
        }
        else if ((a.Attr & 4) == 0) action = -1;
        else
        {
            a.DecideClickAction();    // the CLIK cycle moves on even over a button
            action = w.Hits.OverClickBlockingPart(a, (int)Math.Round(h.X), (int)Math.Round(h.Y)) ? -1 : a.Clac;
        }
        if (action >= 0 && action != int.MaxValue)
        {
            int ev = action switch { 0 => 101, 1 => 102, 2 => 103, 4 => 104, 5 => 105, _ => 0 };
            if (ev != 0 && w.Scripting != null)
            {
                // 1: no such script (nothing runs); 2: the pointer's running script refused it
                int ran = w.Scripting.Of(h).ExecuteFor(a.Family, a.Genus, a.Species, ev, a, EngineValue.Zero, EngineValue.Zero);
                sent.Add(ran == 0 ? $"pointer script {ev}" : $"pointer script {ev} not run ({ran})");
            }
            if (a.Kind != Kind.Creature || action is not (0 or 2))
            {
                w.Message(a.Id, action, C2EWorld.HandId);
                sent.Add(action == 0 ? "activate 1" : $"message {action}");
            }
        }
        return sent.Count == 0 ? null : $"agent {a.Id} ({a.Family} {a.Genus} {a.Species}) {string.Join(", ", sent)}";
    }

    /// <summary>The hand's right button (PointerAgent::ScanInputEvents @004ABED0), as messages FROM the pointer through
    /// the queue: 14 while holding hands, else 5 to what it carries, else 4 to the agent it touches (IsTouching with
    /// ATTR 2). The pickup itself is HandlePickup on delivery (TryToBePickedUp, or holding hands for a creature).
    /// <paramref name="vx"/> is the page's mouse velocity, taken as InputManager::GetMouseVX (VY 0).
    /// False when nothing was sent.</summary>
    public bool RightClick(double vx)
    {
        (MouseVx, MouseVy) = (vx, 0);
        if (Held != null) { w.Message(Holding, 14, C2EWorld.HandId); return true; }
        if (w.Wires.PortRightClick()) return true;
        if (w.Carrying.CarryingOf(w.Hand) is var held && held != 0) { w.Message(held, 5, C2EWorld.HandId); return true; }
        var (px, py) = Hotspot;
        var a = w.Hits.Highest(px, py, x => x.Id != C2EWorld.HandId && (x.Attr & 2) != 0);
        if (a == null) return false;
        w.Message(a.Id, 4, C2EWorld.HandId);
        return true;
    }

    /// <summary>UIButton::Tick @004B4D70, after the part's own animation step: when the pointer's hotspot (position +
    /// +0xCC0/+0xCC4) is over the button (IsOver @004B4CD0: rounded; solid pixels with the option, else the image's
    /// rectangle, edges in), its hover animation (+0x40) isn't empty, and the agent under the pointer (PointerAgent::Find
    /// @004AD010: WhatAmIOver at the hotspot, what it carries excluded) is this button's agent, the hover animation
    /// starts once (EntityImage::SetAnim, unvalidated; +0x4C = 1). Otherwise, if it was playing, the button's own
    /// animation (+0x30, the last ANIM; empty only stops the running one, so the last hover frame stays).</summary>
    internal void ButtonTick(Agent a, ImagePart p)
    {
        if (p.HoverAnim == null || (p.HoverAnim.Length == 0 && !p.Hovering) || w.Get(C2EWorld.HandId) is not Agent h) return;
        var (px, py) = Hotspot;
        if (p.HoverAnim.Length > 0 && w.Hits.PartHit(a, p, Math.Round(px), Math.Round(py), p.ButtonPixel)
            && w.Hits.WhatAmIOver(px, py, w.Get(w.Carrying.CarryingOf(h))) == a)
        {
            if (!p.Hovering) p.SetAnim(p.HoverAnim);
            p.Hovering = true;
            return;
        }
        if (p.Hovering) p.SetAnim(p.ButtonAnim);
        p.Hovering = false;
    }

    /// <summary>InputManager::GetMouseVX/VY @0055F7C0/@0055F7F0: (the screen mouse now − its sample three
    /// SysFlushEventBuffer @0055E850 calls ago, a 3-entry ring) × 1/3 (float). The flush runs in the window message
    /// loop (HandleMessages @00476FC0), so the samples follow real input, not ticks: ours is the page's value
    /// (<see cref="RightClick"/>), zero again after each tick (a still mouse).</summary>
    public double MouseVx, MouseVy;

    /// <summary>PointerAgent::Update @004AB810's first part: +0xC4C = 0 (valid position), the pointer's velocity
    /// (+0xBB8/+0xBBC) = the mouse velocity, and what it carries (+0xB78) gets the same velocity and +0xC10 = 0.</summary>
    internal void UpdateVelocity(Agent h)
    {
        h.InvalidPosition = false;
        (h.Vx, h.Vy) = (PhysicsCore.F(MouseVx), PhysicsCore.F(MouseVy));
        if (w.Get(w.Carrying.CarryingOf(h)) is Agent held)
        {
            (held.Vx, held.Vy) = (h.Vx, h.Vy);
            held.Moving = true;
        }
    }

    /// <summary>PointerAgent::SetName @004AD480 (HAND name): every creature whose noun for the pointer's category
    /// (GetCategoryIdOfAgent) still reads as the old name (GetPlatonicWord(1, cat)) is given the new one
    /// (SetWord(1, cat, name, learnt 1), at the creature's own life stage); then +0xCE8 = name. HAND only calls it when the
    /// name changes.</summary>
    public void SetName(string name)
    {
        int cat = w.Get(C2EWorld.HandId) is { } h ? h.Category : 1;
        foreach (var c in w.Creatures.Values)
            if (c.Linguistic.GetPlatonicWord(1, cat) == Name)
                c.Linguistic.SetWord(1, cat, name, c.Life.Stage, true, c.Engine.Speech);
        Name = name;
    }

    /// <summary>AgentManager::WhatCreatureAmIOver @004A0C60: of the creature collection (in order) but
    /// <paramref name="exclude"/>, a creature whose box (+BCC/+BD0, +C60/+C64, all edges in) holds the point, on the
    /// highest plane (GetPlane(0), strictly higher wins) whose HitTest(x, y, false) is true.</summary>
    Agent? WhatCreatureAmIOver(double x, double y, Agent? exclude)
    {
        Agent? best = null;
        int bestPlane = -1;
        foreach (var c in w.CollectionCreatures)
        {
            if (w.Get(c.State.Self) is not Agent a || a.Garbage || a == exclude || w.InNewc(a)) continue;
            if (!(a.Y <= y && y <= a.Y + a.H && a.X <= x && x <= a.X + a.W)) continue;
            int plane = w.PlaneOf(a);
            if (plane <= bestPlane || !w.Hits.HitTest(a, x, y, false)) continue;
            best = a; bestPlane = plane;
        }
        return best;
    }

    /// <summary>PointerAgent::Update @004AB810's tail, after the move: the creature it carries (+B78; any carried agent
    /// is taken, then fails the skeletal test) or else FindSkeletalCreature @004AD070 (WhatCreatureAmIOver at the
    /// hotspot, the pointer excluded). On a creature, SkeletalCreature::ClickAction (vtable +0xAC) at the ROUNDed
    /// pointer position (not the hotspot): 0 → hover 2, 2 → hover 1, else 0. Each change of +0xCE6 runs the pointer's
    /// event 117 at once (Agent::ExecuteScriptForClassifier @00490E60) FROM that agent (or NULL), P1 the new state, P2 0.
    /// DS's script (2 1 1 117) floats the hint icon 1 1 95 by the pointer with POSE 1 (thigh) or 0 (head).</summary>
    void UpdateHover(Agent h)
    {
        var carried = w.Get(w.Carrying.CarryingOf(h));
        var over = carried is { Garbage: false } ? carried : (Hotspot is var (px, py) ? WhatCreatureAmIOver(px, py, h) : null);
        int state = 0;
        if (over is { Kind: Kind.Creature } cr)
        {
            float x = (float)Math.Round(h.X), y = (float)Math.Round(h.Y);
            int clac = w.Scripting?.Of(cr) != null ? cr.Clac : 0;
            int r = clac is 13 or 14 ? clac
                : w.Bodies.TryGetValue(cr.Id, out var b) && b.Skel is Skeleton s ? s.ClickAction(x, y) : int.MaxValue;
            state = r switch { 0 => 2, 2 => 1, _ => 0 };
        }
        if (state == Hover) return;
        Hover = state;
        if (w.Scripting != null) w.Scripting.Of(h).Execute(117, over, EngineValue.Of(state), EngineValue.Zero);
    }

    /// <summary>PointerAgent::Update @004AB810 after its own scripts (SimpleAgent::Update): holding a creature whose
    /// handle went invalid, it lets go (StopHoldingHandsWithSkeletalCreature @004AB720: the pair cleared; its mouse warp
    /// is input); holding one, PointerAgent::HoldHandsWithSkeletalCreature @004AB7A0 moves it to the creature's extreme
    /// point (GetExtremePoint @0042D420: direction 0 or 2 → 4, the right hand, else 3) minus (5, 10); else it moves to
    /// the mouse. Then the hover event 117 (<see cref="UpdateHover"/>).</summary>
    internal void Update(Agent h)
    {
        if (Holding != 0 && Held == null) LetGo();
        if (Held is Agent held && w.Bodies.TryGetValue(held.Id, out var b) && b.Skel is Skeleton s)
        {
            var p = s.Points[s.Dir is 0 or 2 ? 4 : 3];
            h.X = (float)(p.x - 5f); h.Y = (float)(p.y - 10f);
        }
        else if (!double.IsNaN(MouseX)) { h.X = MouseX; h.Y = MouseY; }
        w.Wires.UpdateDraggedWire();
        UpdateHover(h);
    }
}
