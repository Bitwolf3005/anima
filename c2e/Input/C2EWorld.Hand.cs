using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

public sealed partial class C2EWorld
{
    // ------------------------------------------------------------------------------------
    // the hand: the page's mouse. Its place is saved with the agents.
    // ------------------------------------------------------------------------------------

    public Agent Hand => _byId[HandId];


    /// <summary>The hand clicks an agent: message 0 (activate 1, a pat for a creature) or 2
    /// (deactivate, a slap). Delivered at once, between ticks.</summary>
    public void HandClick(long target, int msg) => Deliver(target, msg, HandId);


    /// <summary>A message 90..100 reaches the UI parts of compound agent <paramref name="to"/> after its event
    /// (CompoundAgent::HandleUI @004A56B0, each part in order). A PAT: BUTT part (UIButton::HandleUI @004B4EC0) acts
    /// only on 92 (mouse down) FROM a valid agent with P1 0: when FROM's hotspot (UIPart::GetHotSpot @004B4A10: the
    /// pointer's hotspot, else the agent's position, GetPosition @0041B370) is over the part (IsOver), it writes its
    /// own message FROM that agent to <paramref name="to"/>, P1 = the part number, P2 0, no delay.
    /// Not ported: UIText::HandleUI @004B77E0 (no PAT: TEXT here). The float-P1 conversion is not read (taken as int).</summary>
    public void UiButtons(Agent to, Agent? from, int msg, EngineValue p1)
    {
        if (msg != 92 || from == null || from.Garbage || Scripting == null || !to.Scripted || to.Script == null) return;
        bool zero = p1.Kind == ValueKind.Int ? p1.Int == 0 : p1.Kind == ValueKind.Float && (int)p1.Float == 0;
        if (!zero) return;
        var (fx, fy) = from.Id == HandId ? Pointer.Hotspot : (from.X, from.Y);
        double hx = Math.Round(fx), hy = Math.Round(fy);
        foreach (var (id, p) in to.Parts.OrderBy(kv => kv.Key).ToList())
        {
            if (p.Text is { Entry: true } t)
            {   // UIText::HandleUI @004B77E0: the rounded hotspot inside the part's current bitmap ([0, w) x [0, h) from
                // the image's position) → InputManager::SetTranslatedCharTarget(this, true)
                var (iw, ih) = Hits.PartSize(p);
                double ix = Math.Round(to.X + p.RelX), iy = Math.Round(to.Y + p.RelY);
                int lx = (int)(hx - ix), ly = (int)(hy - iy);
                if (lx >= 0 && lx < iw && ly >= 0 && ly < ih) Focus.Set(t);
                continue;
            }
            if (p.ButtonMessage < 0 || !Hits.PartHit(to, p, hx, hy, p.ButtonPixel)) continue;
            Scripting.Message(to, from, p.ButtonMessage, EngineValue.Of(id), EngineValue.Zero, 0);
        }
    }

    /// <summary>Camera::WorldToScreen @0057C730 on the main camera: minus the view's top-left (none: unchanged).</summary>
    public (int X, int Y) WorldToScreen(double x, double y) =>
        Cameras.Rect is { } c ? ((int)Math.Floor(x - c[0]), (int)Math.Floor(y - c[1])) : ((int)Math.Floor(x), (int)Math.Floor(y));

    /// <summary>Agent::HandleInputEvents @00490A60 (from Agent::Update when IMSK &amp; the pending mask): each buffered
    /// event whose type is in IMSK runs ExecuteScriptForEvent (vtable +8) FROM null: 73 key down / 74 key up (P1 key),
    /// 75 move (P1 P2 the client position through Camera::ScreenToWorld @0057C6B0, read at this agent's turn), 76 down /
    /// 77 up (P1 button), 78 wheel (P1 delta), 79 char (P1); P2 0 but for 75.</summary>
    void HandleInputEvents(Agent a)
    {
        var input = Input.Pending;
        for (int k = 0; k < input.Count && !a.Garbage; k++)
        {
            var e = input[k];
            if ((a.Imsk & e.Type) == 0) continue;
            int ev, p1 = 0, p2 = 0;
            switch (e.Type)
            {
                case 1: ev = 73; p1 = e.X; break;
                case 2: ev = 74; p1 = e.X; break;
                case 4:
                    ev = 75; p1 = e.X; p2 = e.Y;
                    if (Cameras.Rect is { } c) { p1 += (int)c[0]; p2 += (int)c[1]; }
                    break;
                case 8: ev = 76; p1 = e.B; break;
                case 0x10: ev = 77; p1 = e.B; break;
                case 0x20: ev = 78; p1 = e.B; break;
                case 0x40: ev = 79; p1 = e.X; break;
                default: continue;   // DS passes the previous event number on (never: one bit per type)
            }
            AgentEvent(a, ev, null, EngineValue.Of(p1), EngineValue.Of(p2));
        }
    }

    /// <summary>The hand carries something (a host's touch drop on lift).</summary>
    public bool HandCarries => Carrying.CarryingOf(Hand) != 0;

    /// <summary>Agent::IsTouching(0, 0) on the hand, for the hand's "look" (LinguisticFaculty::HearSentence).</summary>
    public long PointerIsTouching() => Hits.IsTouching(Hand, 0, 0)?.Id ?? 0;


    /// <summary>The creature host's pointer name (Creature::GetPointerName → PointerAgent::GetName).</summary>
    public string GetPointerName() => Pointer.Name;
}
