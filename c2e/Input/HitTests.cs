namespace Anima.C2E.Input;

/// <summary>What is under a point: AgentManager::WhatAmIOver/WhatAmITouching, Agent::IsTouching, the agents' virtual
/// HitTest and the compound parts' rectangles and pixels. The pointer's clicks and buttons (C2EWorld.Hand.cs) and the CAOS
/// HOTS/HOTP/TRAN bindings ask here.</summary>
public sealed class HitTests(C2EWorld w)
{
    /// <summary>AgentManager::WhatAmIOver @004A0DF0: of every agent but the pointer and <paramref name="exclude"/> (what it
    /// carries), the one on the highest plane whose HitTest(x, y, false) is true; on a tie the first in DS's list order
    /// (newest first).</summary>
    public Agent? WhatAmIOver(double x, double y, Agent? exclude) =>
        Highest(x, y, a => a.Id != C2EWorld.HandId && a != exclude);

    /// <summary>AgentManager::WhatAmITouching @004A0B20: as WhatAmIOver, but every agent but <paramref name="self"/>
    /// (the pointer itself may be touched by another) with (ATTR &amp; mask) == value.</summary>
    public Agent? WhatAmITouching(double x, double y, Agent self, int mask, int value) =>
        Highest(x, y, a => a != self && (a.Attr & mask) == value);

    /// <summary>Agent::IsTouching @0048E8C0: WhatAmITouching at the pointer's hotspot (for the pointer), else at the agent's
    /// bottom centre (X + W*0.5, Y + H). HOTS and the hand's "look" ask the pointer with mask 0, value 0.</summary>
    public Agent? IsTouching(Agent self, int mask, int value)
    {
        var (x, y) = self.Id == C2EWorld.HandId ? w.Pointer.Hotspot : (self.X + self.W * 0.5, self.Y + self.H);
        return WhatAmITouching(x, y, self, mask, value);
    }

    /// <summary>The highest-plane agent <paramref name="take"/> accepts whose HitTest(x, y, false) holds; newest first on a tie.</summary>
    internal Agent? Highest(double x, double y, Func<Agent, bool> take)
    {
        Agent? best = null;
        int bestPlane = -1;
        var agents = w.Agents;
        for (int i = agents.Count - 1; i >= 0; i--)          // ourAgentList: newest first
        {
            var a = agents[i];
            if (a.Garbage || !take(a)) continue;
            int plane = w.PlaneOf(a);                        // vtable +0x80 GetPlane(0)
            if (plane <= bestPlane || !HitTest(a, x, y, false)) continue;
            best = a; bestPlane = plane;
        }
        return best;
    }

    /// <summary>The virtual HitTest (vtable +0x6C). SkeletalCreature @0042CCC0: the box, edges included. CompoundAgent
    /// @004A5700 (vehicles too): each part in order, a pixel-perfect part (or <paramref name="pixel"/>) on its solid
    /// pixels at ROUND(x), ROUND(y), else its image's rectangle from the unrounded part position, edges included.
    /// Agent @00493260 (simple agents): the box with the right and bottom edges left out; then, pixel-perfect (TRAN,
    /// default on) or <paramref name="pixel"/>, also a solid pixel of its image. The terrarium's own (non-CAOS)
    /// agents have no image: the box.</summary>
    public bool HitTest(Agent a, double x, double y, bool pixel)
    {
        if (a.Kind == Kind.Creature) return a.X <= x && x <= a.X + a.W && a.Y <= y && y <= a.Y + a.H;
        if (a.Scripted && a.Script != null && !a.Simple)
        {
            foreach (var (_, p) in a.Parts.OrderBy(kv => kv.Key))
            {
                if (p.PixelPerfect || pixel) { if (PartHit(a, p, Math.Round(x), Math.Round(y), true)) return true; }
                else if (PartRect(a, p) is var (l, t, pw, ph) && l <= x && x <= l + pw && t <= y && y <= t + ph) return true;
            }
            return false;
        }
        if (!(a.Y <= y && y < a.Y + a.H && a.X <= x && x < a.X + a.W)) return false;
        if (a.Script == null || !(a.PixelPerfect || pixel)) return true;
        return a.Parts.TryGetValue(0, out var p0) && PartHit(a, p0, Math.Round(x), Math.Round(y), true);
    }

    /// <summary>CompoundAgent::GetPartOver @004A66B0 (HOTP): the highest-numbered part whose image rectangle (agent position
    /// + part offset, the current frame's size, all edges included; no pixel test) holds (x, y); -1 when none does.</summary>
    public int GetPartOver(Agent a, double x, double y)
    {
        foreach (var (i, p) in a.Parts.OrderByDescending(kv => kv.Key))
            if (PartRect(a, p) is var (l, t, pw, ph) && l <= x && x <= l + pw && t <= y && y <= t + ph) return i;
        return -1;
    }

    /// <summary>A part's unrounded rectangle: agent position + part offset, the current frame's size; null without a frame.</summary>
    (double L, double T, int W, int H)? PartRect(Agent a, ImagePart p)
    {
        var frames = w.Files!.Sprite(p.Sprite);
        int f = p.First + p.Image;
        if (f >= frames.Length) return null;
        return ((float)(a.X + p.RelX), (float)(a.Y + p.RelY), frames[f].W, frames[f].H);
    }

    /// <summary>A part's current frame size (a cloned image's own frames, else the sprite's from CloneBase); (0, 0) without one.</summary>
    internal (int W, int H) PartSize(ImagePart p)
    {
        int k = p.First + p.Image;
        if (p.Cloned is { } c) return k >= 0 && k < c.Length ? (c[k].W, c[k].H) : (0, 0);
        var f = w.Files!.Sprite(p.Sprite);
        k += p.CloneBase;
        return k >= 0 && k < f.Length ? (f[k].W, f[k].H) : (0, 0);
    }

    /// <summary>CompoundAgent::ClickAction @004A5A50: true (the click does nothing) with the point inside the image's
    /// rectangle, edges included, of a part with flags +0x1C &amp; 0x48: a UIButton (0x43) or a text entry UIText (0xF).
    /// No pixel test; the position is not rounded.</summary>
    internal bool OverClickBlockingPart(Agent a, int x, int y)
    {
        foreach (var p in a.Parts.Values)
        {
            if (p.ButtonMessage < 0 && p.Text is not { Entry: true }) continue;
            var frames = w.Files!.Sprite(p.Sprite);
            int f = p.First + p.Image;
            if (f >= frames.Length) continue;
            float left = (float)a.X + (float)p.RelX, top = (float)a.Y + (float)p.RelY;
            if (x >= left && y >= top && x <= left + frames[f].W && y <= top + frames[f].H) return true;
        }
        return false;
    }

    /// <summary>The (rounded) point over a part's current image: its rectangle from the rounded part position, both edges
    /// included, or with <paramref name="pixel"/> a solid pixel (EntityImage::IsPixelTransparent: outside the image is
    /// transparent).</summary>
    internal bool PartHit(Agent a, ImagePart p, double x, double y, bool pixel)
    {
        var frames = w.Files!.Sprite(p.Sprite);
        int f = p.First + p.Image;
        if (f >= frames.Length) return false;
        var fr = frames[f];
        double ix = Math.Round(a.X + p.RelX), iy = Math.Round(a.Y + p.RelY);
        if (!pixel) return ix <= x && x <= ix + fr.W && iy <= y && y <= iy + fr.H;
        int lx = (int)(x - ix), ly = (int)(y - iy);
        return lx >= 0 && ly >= 0 && lx < fr.W && ly < fr.H && fr.Solid[ly * fr.W + lx];
    }
}
