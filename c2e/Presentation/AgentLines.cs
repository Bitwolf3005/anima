namespace Anima.C2E.Presentation;

/// <summary>EntityImage::DrawLine on agents: CAOS LINE and Agent::Update's highlight box. Display only.
/// Cut out of <see cref="C2EWorld"/>.</summary>
public sealed class AgentLines(C2EWorld w)
{
    /// <summary>App+0xA0, GAME engine_plane_for_lines: the plane LINE draws at (<see cref="DrawnLine.Plane"/>).</summary>
    public int Plane = 9998;

    /// <summary>EntityImage::DrawLine on a creature's image, a simple agent's or a compound's part 0; nothing on an
    /// agent with no such image.</summary>
    public void DrawLine(Agent a, int x1, int y1, int x2, int y2, byte r, byte g, byte b, byte on = 0, byte off = 0)
    {
        if (w.Scripting?.Of(a) == null) return;   // (made on first use, as before; nothing without scripting)
        ImagePart? part = null;
        if (a.Kind != Kind.Creature && !a.Parts.TryGetValue(0, out part)) return;
        // MainCamera::NewLine @0057E940: cut to the view as it is now
        if (w.Cameras.Rect is { } view && !DrawnLine.Clip(view, ref x1, ref y1, ref x2, ref y2)) return;
        var line = new DrawnLine(x1, y1, x2, y2, r, g, b, on, off, Plane, w.PlaneOf(a) + (part?.Plane ?? 0));
        if (part != null) (part.Lines ??= []).Add(line); else (a.Lines ??= []).Add(line);
    }

    public void ResetLines(Agent a)
    {
        if (w.Scripting?.Of(a) == null) return;
        if (a.Kind == Kind.Creature) a.Lines = null;
        else if (a.Parts.TryGetValue(0, out var part)) part.Lines = null;
    }

    /// <summary>Agent::Update @0048F7DF: last update's box goes (with any other lines on the image), then four solid
    /// lines round the agent while it is highlighted. App+9A is not tested here.</summary>
    internal void DrawHighlight(Agent a)
    {
        if (a.HighlightDrawn) { ResetLines(a); a.HighlightDrawn = false; }
        if (!a.Highlighted) return;
        static int R(float v) => (int)MathF.Round(v);
        float x = (float)a.X, y = (float)a.Y;
        int left = R(x), top = R(y), right = R((float)a.W + x), bottom = R((float)a.H + y);
        var (r, g, b) = ((byte)a.HighlightRed, (byte)a.HighlightGreen, (byte)a.HighlightBlue);
        DrawLine(a, left, top, right, top, r, g, b);
        DrawLine(a, left, top, left, bottom, r, g, b);
        DrawLine(a, left, bottom, right, bottom, r, g, b);
        DrawLine(a, right, top, right, bottom, r, g, b);
        a.HighlightDrawn = true;
    }
}
