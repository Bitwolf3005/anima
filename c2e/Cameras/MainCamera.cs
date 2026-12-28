namespace Anima.C2E.Cameras;

/// <summary>
/// DS's main camera as far as the simulation sees it: its world position, view area and display size.
/// VISI (Camera::Visible @0057B830) tests the view area, float positions are relative to its top-left, CMRX/CMRY read
/// its centre. Rendering, the background sprite and remote cameras are not here.
/// <para>Fields (Camera.obj): +0x4C/+0x50 world position <see cref="X"/>/<see cref="Y"/>; +0x2C/+0x30 the display
/// dimensions <see cref="W"/>/<see cref="H"/> (+0x24/+0x28 = 0) and +0x34..+0x40 the view area <see cref="Rect"/>, both
/// only set by SetViewAndDisplayArea @0057C7E0 (MainCamera's @0057EF00 is the same); +0x44/+0x48 the display-size
/// cap (-1 = none, saved); the background sprite's world top-left (Background +8/+0xC) and pixel size (+0x18/+0x1C).</para>
/// </summary>
public sealed class MainCamera
{
    public int X, Y;
    public int W, H;
    /// <summary>left, top, right = X + W, bottom = Y + H (edges included in Camera::Visible).</summary>
    public readonly int[] Rect = new int[4];
    public int CapW = -1, CapH = -1;
    /// <summary>DisplayEngine +0x64/+0x68, the window's client size: host state, from the save's view area (approx: a
    /// background smaller than the window at save time caps it, see <see cref="FromSave"/>).</summary>
    public int ScreenW, ScreenH;
    /// <summary>The background's world top-left and size: the metaroom rect's left/top and right - left, bottom - top,
    /// i.e. one less than the metaroom's size (ds-start: 1599x1011 for 1600x1012, the save's view1 ints; live case
    /// `camera`).</summary>
    public int BgX, BgY, BgW, BgH;
    /// <summary>A RemoteCamera (a CameraPart's, SCAM) rather than the main camera: same Camera state, plus
    /// RemoteCamera +0x100/+0x104 surface size and +0x108/+0x10C scale (ZOOM). Its metaroom is the one at its own view
    /// position (RemoteCamera::GetMetaRoom @0057FFC0). <see cref="ScreenW"/>/<see cref="ScreenH"/> are the main camera's
    /// (the window's, DisplayEngine +0x64/+0x68); the cap +0x44/+0x48 cuts the view to its size (ZOOM changes it).</summary>
    public bool Remote;
    /// <summary>A remote camera's own background name (BKGD with a camera set, Camera::SetBackground; not in the C2E save of
    /// the camera, so not written); null = it shows its metaroom's current background.</summary>
    public string? BgName;
    public int SurfaceW, SurfaceH;
    public float ScaleX = 1, ScaleY = 1;
    /// <summary>The CameraSprite's screen rect +0xF4..+0x100, saved by RemoteCamera::Write @0057FA90. Display only:
    /// only CameraSprite::SetScreenPosition @0057D470 sets it (draw time); the ctor @0057CAC0 leaves it uninitialised
    /// (ds-start: zeros in 6 of 7, heap bytes in one); on load RemoteCamera::Read hands it to SetCurrentBound
    /// @0057D440 (the sprite's draw bound +0xC..+0x18). Carried as saved, not modelled. The sprite's plane
    /// (+0x20) is not kept: SetPlane @00580000 keeps it equal to the image's plane (all 7 saved ones, checked when the export was written).</summary>
    public int[] SpriteRect = new int[4];

    /// <summary>A camera from a C2E save's MainCamera (Camera::Read @0057BB90): position +0x4C, cap +0x44/+0x48, view
    /// area +0x34; the window size is the view area's size.</summary>
    public static MainCamera FromSave(int[] viewArea, int[] position, int capW, int capH)
    {
        var c = new MainCamera { X = position[0], Y = position[1], CapW = capW, CapH = capH,
                                 ScreenW = viewArea[2] - viewArea[0], ScreenH = viewArea[3] - viewArea[1] };
        Array.Copy(viewArea, c.Rect, 4);
        (c.W, c.H) = (c.ScreenW, c.ScreenH);
        return c;
    }

    /// <summary>A new RemoteCamera (PAT: CMRA → EntityImageWithEmbeddedCamera @00579100 → MainCamera::CreateCamera
    /// @0057E780 → RemoteCamera::RemoteCamera @0057F680): Camera::Camera @00579840 puts the position at (x, y),
    /// Camera::Create @0057A010 the cap at the view size, then SetViewAndDisplayArea (no background yet); surface
    /// +0x100/+0x104 = the camera size, scale = surface / view. The caller then does the metaroom part.</summary>
    public static MainCamera CreateRemote(int x, int y, int viewW, int viewH, int camW, int camH, int screenW, int screenH)
    {
        var c = new MainCamera { Remote = true, X = x, Y = y, CapW = viewW, CapH = viewH, ScreenW = screenW, ScreenH = screenH,
                                 SurfaceW = camW, SurfaceH = camH, ScaleX = (float)camW / viewW, ScaleY = (float)camH / viewH };
        (c.W, c.H) = c.DisplayDimensions();
        (c.Rect[0], c.Rect[1], c.Rect[2], c.Rect[3]) = (x, y, x + c.W, y + c.H);
        return c;
    }

    /// <summary>Camera::CalculateDisplayDimensions @0057AA10 over Background::GetConsideredDisplayArea @004793C0: the
    /// window size, cut to the background's size where that is smaller (0 = none), then the cap, which follows a
    /// smaller width (or a smaller non-zero height) down.</summary>
    public (int w, int h) DisplayDimensions()
    {
        int w = ScreenW, h = ScreenH;
        if (BgW != 0 && BgW < w) w = BgW;
        if (BgH != 0 && BgH < h) h = BgH;
        if (CapW != -1 && CapH != -1)
        {
            if (CapW < w || w == 0) w = CapW; else CapW = w;
            if (h <= CapH && h != 0) CapH = h; else h = CapH;
        }
        return (w, h);
    }

    /// <summary>Camera::NormaliseWorldCoordinates @0057AA80: keep the view inside the background, the left/top edge
    /// winning when the background is smaller than the view.</summary>
    public void NormaliseWorldCoordinates(ref int x, ref int y)
    {
        var (w, h) = DisplayDimensions();
        if (BgW < x - BgX + w) x = BgW - w + BgX;
        if (BgH < y - BgY + h) y = BgH - h + BgY;
        if (x - BgX < 0) x = BgX;
        if (y - BgY < 0) y = BgY;
    }

    /// <summary>Camera::NormaliseWorldPosition @0057A9B0, then vtable +0x54 SetViewAndDisplayArea @0057C7E0.</summary>
    public void NormaliseWorldPosition()
    {
        NormaliseWorldCoordinates(ref X, ref Y);
        (W, H) = DisplayDimensions();
        (Rect[0], Rect[1], Rect[2], Rect[3]) = (X, Y, X + W, Y + H);
    }

    /// <summary>Camera::CentriseCoordinates @0057AFF0 (C's truncating division).</summary>
    public void Centrise(ref int x, ref int y) { x -= W / 2; y -= H / 2; }

    /// <summary>Camera::GetViewCentre @0057C7B0 (CMRX/CMRY).</summary>
    public (int x, int y) ViewCentre => (W / 2 + Rect[0], H / 2 + Rect[1]);

    /// <summary>Camera::IsPointOnScreen @0057B590, edges included.</summary>
    public bool IsPointOnScreen(int x, int y) => Rect[0] <= x && x <= Rect[2] && Rect[1] <= y && y <= Rect[3];

    /// <summary>Camera::MoveTo @0057A6A0: pan != 0 → PanTo, else jump and normalise.</summary>
    public void MoveTo(int x, int y, int pan)
    {
        if (pan != 0) { PanTo(x, y); return; }
        (X, Y) = (x, y);
        NormaliseWorldPosition();
    }

    /// <summary>Camera::PanTo @0057A750: the target normalised, the distance to go cut toward zero to a multiple of 4
    /// (+0xC/+0x10), the step (+4/+8) and the distance moved (+0x14/+0x18) zeroed. The view doesn't move here:
    /// <see cref="Pan"/> walks it there, one step per render.</summary>
    public void PanTo(int x, int y)
    {
        NormaliseWorldCoordinates(ref x, ref y);
        int dx = x - X, dy = y - Y;
        (PanLeftX, PanLeftY) = (dx - dx % 4, dy - dy % 4);
        (PanStepX, PanStepY, PanMovedX, PanMovedY) = (0, 0, 0, 0);
    }

    /// <summary>The pan (Camera.obj, all saved by Camera::Write): +4/+8 the step, +0xC/+0x10 the distance left, +0x14/+0x18
    /// the distance moved.</summary>
    public int PanStepX, PanStepY, PanLeftX, PanLeftY, PanMovedX, PanMovedY;

    /// <summary>Camera::Pan @0057A7B0, once per MainCamera::Render: nothing left → all zero, false. Else per axis the
    /// step speeds up by 8 over the first half (distance left beyond the distance moved), slows by 8 after (not below 4),
    /// and takes the rest when it is within 8 or within the step; then MoveBy (normalised: a clamped pan still counts
    /// the step as done).</summary>
    public bool Pan()
    {
        if (PanLeftX == 0 && PanLeftY == 0)
        {
            (PanStepX, PanStepY, PanMovedX, PanMovedY) = (0, 0, 0, 0);
            return false;
        }
        PanStepX = PanAxis(PanLeftX, PanStepX, PanMovedX);
        PanStepY = PanAxis(PanLeftY, PanStepY, PanMovedY);
        MoveBy(PanStepX, PanStepY);
        PanMovedX += PanStepX; PanMovedY += PanStepY;
        PanLeftX -= PanStepX; PanLeftY -= PanStepY;
        return true;
    }

    static int PanAxis(int left, int step, int moved)
    {
        if (left < 0)
        {
            if (left >= -8 || step <= left) return left;
            if (left < moved) return step - 8;
            return step + 8 < -3 ? step + 8 : -4;
        }
        if (left == 0) return 0;
        if (left < 9 || left <= step) return left;
        if (moved < left) return step + 8;
        return step - 8 > 3 ? step - 8 : 4;
    }

    /// <summary>RemoteCamera::ZoomBy @0057F990 (ZOOM, vtable +0x2C): (x, y) = the view centre when either is -1, else
    /// CentreOn there; the cap +0x44/+0x48 grows by <paramref name="d"/> when both stay above 0 and below the window
    /// (DisplayEngine +0x64/+0x68, <paramref name="winW"/>/<paramref name="winH"/>); the scale = surface / cap; vtable
    /// +0x54 SetViewAndDisplayArea; CentreOn (x, y) again. The drawing surface is presentation.</summary>
    public void ZoomBy(int d, int x, int y, int winW, int winH)
    {
        if (x == -1 || y == -1) (x, y) = ViewCentre;
        else CentreOn(x, y, 0);
        if (0 < CapW + d && CapW + d < winW && 0 < CapH + d && CapH + d < winH) { CapW += d; CapH += d; }
        ScaleX = (float)SurfaceW / CapW;
        ScaleY = (float)SurfaceH / CapH;
        (W, H) = DisplayDimensions();
        (Rect[0], Rect[1], Rect[2], Rect[3]) = (X, Y, X + W, Y + H);
        CentreOn(x, y, 0);
    }

    /// <summary>+0x78..+0x80: the middle-mouse drag and the mouse's last client position (not saved).</summary>
    public bool Dragging;
    public int DragX, DragY;

    /// <summary>The stepping of Camera::KeepUpThenWithMouse @0057B0A0, once a frame: while an axis has a direction (key or
    /// screen edge) it walks up <paramref name="up"/> (px a render); on release it walks <paramref name="down"/> back from
    /// the same count, in the last direction. True if the view moved.</summary>
    public bool KeyScroll(int dirX, int dirY, byte[] up, byte[] down)
    {
        Axis(ref dirX, ref scrollCountX, ref scrollLastX, ref scrollSpeedX);
        Axis(ref dirY, ref scrollCountY, ref scrollLastY, ref scrollSpeedY);
        if (scrollSpeedX * dirX == 0 && scrollSpeedY * dirY == 0) return false;
        MoveBy(scrollSpeedX * dirX, scrollSpeedY * dirY);
        return true;

        void Axis(ref int dir, ref int count, ref int last, ref int speed)
        {
            if (dir != 0)
            {
                count = Math.Min(count + 1, up.Length);
                if (count > 0) speed = up[count - 1];
                last = dir;
            }
            else if (count != 0 && down.Length > 0)
            {
                count = Math.Min(count, down.Length);
                (dir, speed) = (last, down[count - 1]);
                count--;
            }
        }
    }
    int scrollCountX, scrollCountY, scrollLastX, scrollLastY, scrollSpeedX, scrollSpeedY;

    /// <summary>Camera::MoveBy @0057A700 (DoUpdateAfterAdjustments only flags a redraw).</summary>
    public void MoveBy(int dx, int dy)
    {
        X += dx; Y += dy;
        NormaliseWorldPosition();
    }

    /// <summary>The tracked agent (Camera +0x54, 0 = none) and Track's arguments: +0x58/+0x5C the rectangle's x/y
    /// percent, +0x60 the style (0 brittle, 1 flexible, 2 hard), +0x74 the metaroom transition; DoTrackingChecks keeps
    /// +0x64 (in the rectangle at the last check) and +0x68/+0x6C (the view position then); +0x70 the tracked agent's
    /// metaroom (SetTrackMetaRoom). All saved by Camera::Write.</summary>
    public long Track;
    public int TrackXPct, TrackYPct, TrackStyle, TrackTransition, TrackCheckX, TrackCheckY, TrackMetaroom;
    public bool TrackInRect;

    /// <summary>Camera::InTrackingRectangle @0057ADF0 for a centre already truncated (__ftol of Agent::GetCentre): the
    /// view rect cut by (size - pct% of size) / 2 on each side (the far edge at least one past the near one), no cut on
    /// an edge the view shares with (or passes) the metaroom's (<paramref name="mx"/>.. its location); (dx, dy) brings
    /// the centre back inside.</summary>
    public bool InTrackingRectangle(int cx, int cy, int mx, int my, int mw, int mh, out int dx, out int dy)
    {
        int l = Rect[0], t = Rect[1], r = Rect[2], b = Rect[3];
        int w = r - l, h = b - t;
        int ix = (w - TrackXPct * w / 100) / 2, iy = (h - TrackYPct * h / 100) / 2;
        int l2 = l + ix, r2 = r - ix, t2 = t + iy, b2 = b - iy;
        if (r2 < l2) r2 = l2 + 1;
        if (b2 < t2) b2 = t2 + 1;
        if (t <= my) t2 = t;
        if (my - 1 + mh <= b) b2 = b;
        if (l <= mx) l2 = l;
        if (!(r < mx - 1 + mw)) r2 = r;
        dx = cx < l2 ? l2 - cx : r2 < cx ? r2 - cx : 0;
        dy = cy < t2 ? t2 - cy : b2 < cy ? b2 - cy : 0;
        return dx == 0 && dy == 0;
    }

    /// <summary>Camera::DoTrackingChecks @0057C920 (after TrackObject or a pan step): out of the rectangle, brittle
    /// stops tracking and hard is pulled after it; then the check's view position and whether it was inside.</summary>
    public void TrackingChecks(bool inside, int dx, int dy, Action stopTracking)
    {
        if (!inside)
        {
            if (TrackStyle == 0) stopTracking();
            else if (TrackStyle == 2) MoveBy(-dx, -dy);
        }
        (TrackCheckX, TrackCheckY, TrackInRect) = (X, Y, inside);
    }

    /// <summary>Camera::CentreOn @0057B020: pan 2 = pan only when the point is on screen.</summary>
    public void CentreOn(int x, int y, int pan)
    {
        bool p = pan == 2 ? IsPointOnScreen(x, y) : pan != 0;
        Centrise(ref x, ref y);
        if (p) PanTo(x, y); else MoveTo(x, y, 0);
    }

    /// <summary>Camera::DoChangeMetaRoom @0057A2B0 (via MainCamera::ChangeMetaRoom @0057EAC0, rest presentation): the
    /// new background (the metaroom's rect), then the position: DS quirk, (0, 0) puts the rect's <b>top</b> in x and its
    /// <b>left</b> in y; else (x, y), centred first if asked (with the old display size). Then normalised.</summary>
    public void DoChangeMetaRoom(int left, int top, int right, int bottom, int x, int y, bool centre)
    {
        SetBackground(left, top, right, bottom);
        if (x == 0 && y == 0) (X, Y) = (top, left);
        else
        {
            if (centre) Centrise(ref x, ref y);
            (X, Y) = (x, y);
        }
        NormaliseWorldPosition();
    }

    /// <summary>The background for the metaroom rect (left, top, right = left + w - 1, bottom = top + h - 1).</summary>
    public void SetBackground(int left, int top, int right, int bottom) => (BgX, BgY, BgW, BgH) = (left, top, right - left, bottom - top);

    public void Write(BinaryWriter o)
    {
        foreach (int v in new[] { X, Y, W, H, Rect[0], Rect[1], Rect[2], Rect[3], CapW, CapH, ScreenW, ScreenH, BgX, BgY, BgW, BgH })
            o.Write(v);
        foreach (int v in new[] { PanStepX, PanStepY, PanLeftX, PanLeftY, PanMovedX, PanMovedY, TrackXPct, TrackYPct, TrackStyle,
                                  TrackTransition, TrackCheckX, TrackCheckY, TrackMetaroom })
            o.Write(v);
        o.Write(Track); o.Write(TrackInRect);
        o.Write(Remote); o.Write(SurfaceW); o.Write(SurfaceH); o.Write(ScaleX); o.Write(ScaleY);
        foreach (int v in SpriteRect) o.Write(v);
    }

    public static MainCamera Read(BinaryReader i)
    {
        var c = new MainCamera();
        (c.X, c.Y, c.W, c.H) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        for (int k = 0; k < 4; k++) c.Rect[k] = i.ReadInt32();
        (c.CapW, c.CapH, c.ScreenW, c.ScreenH) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        (c.BgX, c.BgY, c.BgW, c.BgH) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        (c.PanStepX, c.PanStepY, c.PanLeftX, c.PanLeftY, c.PanMovedX, c.PanMovedY) =
            (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        (c.TrackXPct, c.TrackYPct, c.TrackStyle, c.TrackTransition) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        (c.TrackCheckX, c.TrackCheckY, c.TrackMetaroom) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
        (c.Track, c.TrackInRect) = (i.ReadInt64(), i.ReadBoolean());
        (c.Remote, c.SurfaceW, c.SurfaceH, c.ScaleX, c.ScaleY) = (i.ReadBoolean(), i.ReadInt32(), i.ReadInt32(), i.ReadSingle(), i.ReadSingle());
        for (int k = 0; k < 4; k++) c.SpriteRect[k] = i.ReadInt32();
        return c;
    }
}
