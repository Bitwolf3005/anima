namespace Anima.C2E.Cameras;

/// <summary>The main camera and the remote ones (SCAM, PAT: CMRA): META, CMRP/CMRA/CMRT, TRCK, SCOL and the camera part
/// of MainCamera::Render. Cut out of <see cref="C2EWorld"/>. The current metaroom and the
/// metaroom locations are the map's (on the world).</summary>
public sealed class CameraSet(C2EWorld w)
{
    /// <summary>The main camera, from a C2E save's MainCamera; null = no camera (a world not made from a
    /// save). META, CMRP/CMRA/CMRT move it; tracking (TRCK) runs in <see cref="Render"/> (MainCamera::Render,
    /// Camera::TrackObject), after the world tick.</summary>
    public MainCamera? Main;
    /// <summary>The main camera's view area (left, top, right, bottom): VISI tests against it.</summary>
    public int[]? Rect => Main?.Rect;
    /// <summary>MetaRoom +0x18/+0x1C, the default camera position (Map::Get/SetMetaRoomDefaultCameraLocation
    /// @00514C50/@00514CB0): AddMetaRoom sets the top-left, World::SetMetaRoom the leaving camera's position. DS
    /// doesn't save it, and MetaRoom's Read path (CreateNewMetaRoom @0050D1B0) leaves it uninitialised heap; World::Read's
    /// SetMetaRoom then sets the current metaroom's. Approx: an unset one reads as the metaroom's top-left. Ours saved.</summary>
    public readonly Dictionary<int, (int X, int Y)> MetaroomDefault = new();

    (int X, int Y) DefaultCamera(int id, int x0, int y0) => MetaroomDefault.TryGetValue(id, out var p) ? p : (x0, y0);

    /// <summary>DS's main camera at app start: App::SetUpMainView @0054E4D0 → MainCamera::StartUp
    /// @0057D960 → Camera::Create @0057A010 at (0, 0) with no cap (-1, -1); the window from user.cfg's
    /// WindowLeft/Top/Right/Bottom (default 806x625, an 800x600 client). The start background ("GreatOutdoors") is
    /// not a metaroom: no background bounds here, the view is the window until the first META.</summary>
    public void StartMain(int screenW, int screenH)
    {
        var v = Main = new MainCamera { ScreenW = screenW, ScreenH = screenH };
        (v.W, v.H) = v.DisplayDimensions();
        (v.Rect[0], v.Rect[1], v.Rect[2], v.Rect[3]) = (0, 0, v.W, v.H);
    }

    /// <summary>The window's client size from a DS install's user.cfg (MainCamera::StartUp's WindowLeft/Top/Right/Bottom,
    /// defaults 0, 0, 806, 625). The client is the rect less the window frame, 16 x 39 as measured live on Windows 11
    /// (e.g. a 1139x866 window rect → WNDW/WNDH 1123x827; GetWindowRect counts the 8 px invisible borders).
    /// The frame depends on the Windows version and theme (806x625 was meant as 800x600 on DS's own Windows).</summary>
    public static (int W, int H) WindowClientSize(string installDir)
    {
        var cfg = GameInstall.UserSettings(installDir);
        int l = cfg.Get("WindowLeft", 0), t = cfg.Get("WindowTop", 0), r = cfg.Get("WindowRight", 806), b = cfg.Get("WindowBottom", 625);
        if (r - l < 100 || b - t < 100) (l, t, r, b) = (0, 0, 806, 625);    // StartUp: an invalid rect → the default
        return (r - l - 16, b - t - 39);
    }

    /// <summary>World::SetMetaRoom @00520110 (META, World::Read, CMRP/CMRA/CMRT into another metaroom): the current
    /// metaroom's default camera = the camera's position, the new current metaroom, then, when its background name
    /// isn't empty (Map::GetCurrentBackground @00516770), the main camera's metaroom change at (x, y) or, when either is
    /// negative, the metaroom's default. False (run error 0x26 in the callers) for a metaroom that doesn't exist. The
    /// transition (Flip), the music (TaskMusic) and the background load are presentation (Flip: the host); approx: ours assumes the
    /// background file loads (DS keeps the view where it was when CameraSprite::Create fails).</summary>
    public bool SetMetaRoom(int id, int x, int y, bool centre, int transition = 0)
    {
        if (Main is { } v && w.Map.MetaRoomLocation(w.CurrentMetaroom, out _, out _, out _, out _))
            MetaroomDefault[w.CurrentMetaroom] = (v.X, v.Y);
        if (!w.Map.MetaRoomLocation(id, out int x0, out int y0, out int mw, out int mh)) return false;
        w.CurrentMetaroom = id;
        if (Main != null && w.MetaroomBackground.ContainsKey(id))
        {
            if (x < 0 || y < 0) (x, y) = DefaultCamera(id, x0, y0);
            var (ow, oh) = (Main.W, Main.H);
            Main.DoChangeMetaRoom(x0, y0, x0 + mw - 1, y0 + mh - 1, x, y, centre);
            // MainCamera::ChangeMetaRoom @0057EAC0 → App::WindowHasResized @0054E8E0 when the display size changed (DS also
            // tests background <= dims; approx: size change only); the main loop then runs event 123 on every agent
            if (Main.W != ow || Main.H != oh) w.WindowResized = true;
            w.Flip(transition);
        }
        return true;
    }

    /// <summary>META @0046C570. Main camera (+0x60 null): World::SetMetaRoom, run error 0x26 for none. Remote (SCAM):
    /// the metaroom's location (0x26 for none); when its background name isn't empty, x or y negative → its default
    /// camera, then vtable +0x14 Camera::ChangeMetaRoom @0057A590 on that camera only (no transition, not centred; the
    /// current metaroom stays).</summary>
    public void Meta(MainCamera? cam, int id, int x, int y, int transition = 0)
    {
        if (cam == null)
        {
            if (!SetMetaRoom(id, x, y, false, transition)) throw new EngineError(0x26, $"Invalid metaroom {id}");
            return;
        }
        if (!w.Map.MetaRoomLocation(id, out int x0, out int y0, out int mw, out int mh))
            throw new EngineError(0x26, $"Invalid metaroom {id}");
        if (!w.MetaroomBackground.ContainsKey(id)) return;
        if (x < 0 || y < 0) (x, y) = DefaultCamera(id, x0, y0);
        cam.DoChangeMetaRoom(x0, y0, x0 + mw - 1, y0 + mh - 1, x, y, false);
    }

    /// <summary>META rv @0046D530: a remote camera's (SCAM) metaroom at its view centre (Camera::GetViewCentre; run
    /// error 0x26 for none), else Map::GetCurrentMetaRoom.</summary>
    public int MetaOf(MainCamera? cam)
    {
        if (cam == null) return w.CurrentMetaroom;
        var (cx, cy) = cam.ViewCentre;
        return w.Map.MetaRoomIdAt(cx, cy, out int id) ? id : throw new EngineError(0x26, "META: camera in no metaroom");
    }

    /// <summary>DisplayHandlers::CameraHelper @00461A10 (CMRP/CMRA/CMRT): the point's metaroom (run error 0x26 outside
    /// the map or in no metaroom). Main camera (+0x60 null): the current one → CentreOn or MoveTo, else SetMetaRoom.
    /// Remote (SCAM): the metaroom's location (0x26); its background name empty → nothing; x or y negative → its default
    /// camera (0x26 for none); the metaroom at the camera's own view centre (vtable +0x18) the same → CentreOn/MoveTo on
    /// it, else vtable +0x14 Camera::ChangeMetaRoom @0057A590 on it only (transition 0, centred as asked).</summary>
    public void CameraTo(MainCamera? cam, int x, int y, int pan, bool centre)
    {
        if (cam == null && Main == null) return;       // a world without a camera
        if (!w.Map.MetaRoomIdAt(x, y, out int id)) throw new EngineError(0x26, $"No metaroom at ({x}, {y})");
        if (cam == null)
        {
            if (id == w.CurrentMetaroom)
            {
                if (centre) Main!.CentreOn(x, y, pan); else Main!.MoveTo(x, y, pan);
            }
            else if (!SetMetaRoom(id, x, y, centre)) throw new EngineError(0x26, $"Invalid metaroom {id}");
            return;
        }
        if (!w.Map.MetaRoomLocation(id, out int x0, out int y0, out int mw, out int mh))
            throw new EngineError(0x26, $"Invalid metaroom {id}");
        if (!w.MetaroomBackground.ContainsKey(id)) return;
        if (x < 0 || y < 0) (x, y) = DefaultCamera(id, x0, y0);
        var (cx, cy) = cam.ViewCentre;
        if (w.Map.MetaRoomIdAt(cx, cy, out int cid) && cid == id)
        {
            if (centre) cam.CentreOn(x, y, pan); else cam.MoveTo(x, y, pan);
        }
        else cam.DoChangeMetaRoom(x0, y0, x0 + mw - 1, y0 + mh - 1, x, y, centre);
    }

    /// <summary>The camera-moving part of MainCamera::Render @0057DFC0, after the world tick (<see cref="C2EWorld.RunTick"/>):
    /// a tracked agent gone → StopTracking; a pan step, else the middle-mouse drag or wheel, else the pointer's
    /// CameraPositionNotify and TrackObject (edge scrolling and the arrow keys: the host's <see cref="KeyScroll"/>); DoTrackingChecks; Camera::Update @0057A900
    /// (normalise, SetViewAndDisplayArea, each floating agent's CameraPositionNotify in list order); SetTrackMetaRoom.
    /// Approx: the pointer keeps its world position (DS: the mouse keeps its screen position, so the pointer moves
    /// with the view); remote cameras (+0x108) and the redraw are presentation.</summary>
    public void Render()
    {
        if (Main is not { } v) return;
        if (v.Track != 0 && w.Get(v.Track) is not { Garbage: false }) StopTracking(v);
        if (!v.Pan() && !MiddleMouseDragWheel(v)) TrackObject(v);
        TrackingChecks(v);
        v.NormaliseWorldPosition();
        NotifyFloaters();
        if (v.Track != 0 && w.Get(v.Track) is { } t2) v.TrackMetaroom = MetaRoomAtCentre(v, t2);
        // the remote list (+0x108): RemoteCamera::Render @0057FA60, Pan, else TrackObject; DoTrackingChecks
        foreach (var c in Remotes().ToList()) { if (!c.Pan()) TrackObject(c); TrackingChecks(c); }
    }

    /// <summary>Camera::Update's floating list: each floating agent's CameraPositionNotify, in list order.</summary>
    void NotifyFloaters()
    {
        foreach (var a in w.Agents.Where(a => !a.Garbage && a.Floating && a.Carrier == 0 && a.Id != C2EWorld.HandId).OrderBy(a => a.FloatSeq).ToList())
            w.Floaters.CameraPositionNotify(a);
    }

    /// <summary>Camera::MiddleMouseDragMouseWheel @0057B460, over the tick's input events: the middle button down starts
    /// a drag (SCOL 4) and up ends it, a move drags the view against the mouse, the wheel (SCOL 8, off under DS's own
    /// script) scrolls up and down by its delta. True while dragging or when the view moved.</summary>
    bool MiddleMouseDragWheel(MainCamera v)
    {
        int dx = 0, dy = 0;
        foreach (var e in w.Input.Pending)
        {
            if (e.Type == 8 && e.B == 4 && (ScrollFlags & 4) != 0) (v.Dragging, v.DragX, v.DragY) = (true, e.X, e.Y);
            else if (e.Type == 0x10 && e.B == 4) v.Dragging = false;
            else if (v.Dragging && e.Type == 4)
            {
                dx += v.DragX - e.X; dy += v.DragY - e.Y;
                (v.DragX, v.DragY) = (e.X, e.Y);
            }
            if (e.Type == 0x20 && (ScrollFlags & 8) != 0) dy -= e.B;
        }
        if (dx == 0 && dy == 0) return v.Dragging;
        v.MoveBy(dx, dy);
        return true;
    }

    /// <summary>The edge and arrow-key scrolling of Camera::KeepUpThenWithMouse @0057B0A0: host input, so the host calls
    /// it once a frame, not <see cref="Render"/>. In full screen (SCOL 1) a mouse within 2 px of an edge scrolls that way;
    /// a held arrow key (SCOL 2) wins on its axis. Not while dragging. Then Camera::Update moves the floaters.</summary>
    public void KeyScroll()
    {
        if (Main is not { } v || v.Dragging) return;
        int dirX = 0, dirY = 0;
        if (w.FullScreen && (ScrollFlags & 1) != 0)
        {
            dirX = w.Input.MouseX <= 2 ? -1 : w.Input.MouseX >= v.W - 2 ? 1 : 0;
            dirY = w.Input.MouseY <= 2 ? -1 : w.Input.MouseY >= v.H - 2 ? 1 : 0;
        }
        var keys = w.Input.KeysDown;
        int Held(int less, int more, int else_) => keys.Contains(less) ? -1 : keys.Contains(more) ? 1 : else_;
        // not with Shift, Ctrl or Alt, nor while the entry part with the keys holds text (UIText::AllowScroll @004B6E30)
        if ((ScrollFlags & 2) != 0 && !keys.Contains(0x10) && !keys.Contains(0x11) && !keys.Contains(0x12)
            && w.Focus.Entry() is not { T.Text.Length: > 0 })
            (dirX, dirY) = (Held(0x25, 0x27, dirX), Held(0x26, 0x28, dirY));
        if (v.KeyScroll(dirX, dirY, ScrollUp, ScrollDown)) NotifyFloaters();
    }

    /// <summary>SCOL: App+0x18 (1 edges, 2 arrow keys, 4 middle drag, 8 wheel) and the step tables App+0x1C, +0x2C. The
    /// values before a SCOL runs are those DS's own script sets (approx).</summary>
    public int ScrollFlags = 7;
    public byte[] ScrollUp = [1, 4, 9, 16, 25, 36, 49], ScrollDown = [0, 1, 4, 9, 16, 25, 36];

    /// <summary>The host's window changed size (App::WindowHasResized): the view follows, event 123 next tick.</summary>
    public void ResizeWindow(int width, int height)
    {
        if (Main is not { } v || (v.ScreenW == width && v.ScreenH == height)) return;
        (v.ScreenW, v.ScreenH) = (width, height);
        v.NormaliseWorldPosition();
        NotifyFloaters();
        w.WindowResized = true;
    }

    public void ScrollView(int x, int y)
    {
        if (Main is not { } v) return;
        v.MoveTo(x, y, 0);
        NotifyFloaters();
    }

    /// <summary>MainCamera +0x108..+0x10C, the remote list, as (agent id, part) in creation order.
    /// MainCamera::CreateCamera @0057E780 (PAT: CMRA) appends; RemoveCamera @0057E840 (from ~EntityImageWithEmbeddedCamera
    /// @00579360: PAT: KILL's DestroyPart, KILL's CompoundAgent::Trash @004A5080, which deletes every part at once) erases
    /// in place. On load MainCamera::Read @0057ECC0 rebuilds it from the saved list (SaveImport, `main_camera.remote`;
    /// checked live); EntityImageWithEmbeddedCamera::Read's AddCamera @0057E900 only adds the sprite.</summary>
    public readonly List<(long Agent, int Part)> RemoteList = new();

    /// <summary>The listed RemoteCameras, in list order.</summary>
    public IEnumerable<MainCamera> Remotes() =>
        RemoteList.Select(e => w.Get(e.Agent) is { Garbage: false, Script: not null } ra && ra.Parts.TryGetValue(e.Part, out var p) ? p.Camera : null)
                  .Where(c => c != null).Select(c => c!);

    /// <summary>Camera::DoTrackingChecks @0057C920.</summary>
    void TrackingChecks(MainCamera v)
    {
        if (v.Track != 0 && w.Get(v.Track) is { } t && TrackRect(v, t, out int dx, out int dy) is bool inside)
            v.TrackingChecks(inside, dx, dy, () => StopTracking(v));
    }

    /// <summary>A metaroom's background and where it starts in the world (its top-left); null: none.</summary>
    public (string Name, int X, int Y)? Background(int metaroom)
    {
        if (!w.MetaroomBackground.TryGetValue(metaroom, out var name)) return null;
        foreach (var m in w.Metarooms)
            if (m.Id == metaroom) return (name, (int)m.X0, (int)m.Y0);
        return null;
    }

    /// <summary>The current metaroom's background (what the main camera shows).</summary>
    public (string Name, int X, int Y)? CurrentBackground => Background(w.CurrentMetaroom);

    /// <summary>The background of the metaroom at a world point (SNAP's picture); null: none.</summary>
    public (string Name, int X, int Y)? BackgroundAt(int x, int y) =>
        w.Map.MetaRoomIdAt(x, y, out int id) ? Background(id) : null;

    /// <summary>The host's next-metaroom key (ours, DS has none): the next metaroom with a background, by id.</summary>
    public void CycleMetaRoom()
    {
        var ids = w.Metarooms.Select(m => m.Id).Where(w.MetaroomBackground.ContainsKey).OrderBy(i => i).ToList();
        if (ids.Count > 0) SetMetaRoom(ids[(ids.IndexOf(w.CurrentMetaroom) + 1) % ids.Count], -1, -1, false);
    }

    /// <summary>The camera's metaroom (vtable +0x60): the main camera's is the current one (Camera::GetMetaRoom); a remote
    /// one's the metaroom at its own view position (RemoteCamera::GetMetaRoom @0057FFC0; -1 for none).</summary>
    public int MetaroomOf(MainCamera v) => !v.Remote ? w.CurrentMetaroom : w.Map.MetaRoomIdAt(v.X, v.Y, out int id) ? id : -1;

    static (int x, int y) TruncCentre(Agent a) => ((int)(float)a.CentreX, (int)(float)a.CentreY);   // __ftol of Agent::GetCentre

    /// <summary>Map::GetMetaRoomIDForPoint for the agent's centre (Camera::SetTrackMetaRoom @0057AB90; -1 for none:
    /// DS leaves +0x70 as it was, approx).</summary>
    int MetaRoomAtCentre(MainCamera v, Agent a) =>
        w.Map.MetaRoomIdAt((float)a.CentreX, (float)a.CentreY, out int id) ? id : v.TrackMetaroom;

    /// <summary>Camera::InTrackingRectangle @0057ADF0 against the camera's metaroom (vtable +0x60 GetMetaRoom). False with
    /// (0, 0) when the metaroom has no location (DS returns without setting them).</summary>
    bool TrackRect(MainCamera v, Agent t, out int dx, out int dy)
    {
        (dx, dy) = (0, 0);
        if (!w.Map.MetaRoomLocation(MetaroomOf(v), out int mx, out int my, out int mw, out int mh)) return false;
        var (cx, cy) = TruncCentre(t);
        return v.InTrackingRectangle(cx, cy, mx, my, mw, mh, out dx, out dy);
    }

    /// <summary>Camera::TrackObject @0057AC90 (main) / RemoteCamera::TrackObject @0057FD50. Main: when tracking and (not
    /// flexible, or flexible with the agent inside at the last check and the view not moved since) and the agent is out
    /// of the rectangle: its centre's metaroom; the current one → MoveBy back; else (hard, or another metaroom than the
    /// tracked one) the pointer drops what it carries (DecideIfCarriedAgentShouldBeDropped, forced) and
    /// World::SetMetaRoom(it, the transition, the centre, centred). Remote: flexible needs only the last check inside;
    /// the centre ROUNDed; its own metaroom (at its view position) → MoveBy back; else (hard, or another than the tracked
    /// one) vtable +0x14 Camera::ChangeMetaRoom @0057A590 on itself only: the metaroom's background at the centre, not
    /// centred, no transition (DoChangeMetaRoom, Update).</summary>
    bool TrackObject(MainCamera v)
    {
        if (v.Track == 0 || w.Get(v.Track) is not { Garbage: false } t) return false;
        if (v.Remote)
        {
            if (v.TrackStyle == 1 && !v.TrackInRect) return false;
            if (TrackRect(v, t, out int rdx, out int rdy)) return false;
            int rx = (int)MathF.Round((float)t.CentreX), ry = (int)MathF.Round((float)t.CentreY);
            if (!w.Map.MetaRoomIdAt(rx, ry, out int rid)) return false;
            if (rid == MetaroomOf(v)) { v.MoveBy(-rdx, -rdy); return true; }
            if (v.TrackStyle != 2 && v.TrackMetaroom == rid) return false;
            if (!w.Map.MetaRoomLocation(rid, out int x0, out int y0, out int mw, out int mh)) return false;
            v.DoChangeMetaRoom(x0, y0, x0 + mw - 1, y0 + mh - 1, rx, ry, false);
            return true;
        }
        if (v.TrackStyle == 1 && !(v.TrackInRect && v.TrackCheckX == v.X && v.TrackCheckY == v.Y)) return false;
        if (TrackRect(v, t, out int dx, out int dy)) return false;
        float fx = (float)t.CentreX, fy = (float)t.CentreY;
        if (!w.Map.MetaRoomIdAt(fx, fy, out int id)) return false;   // Map::GetMetaRoomIDForPoint on the float centre
        if (id == w.CurrentMetaroom) { v.MoveBy(-dx, -dy); return true; }
        if (v.TrackStyle == 2 || v.TrackMetaroom != id)
        {
            if (w.GetCarried(C2EWorld.HandId) is long held and not 0 && w.Get(held) is { } h && w.Get(C2EWorld.HandId) is { } hand)
                w.Carrying.TryToBeDropped(h, hand, EngineValue.Zero, EngineValue.Zero, true);
            SetMetaRoom(id, (int)fx, (int)fy, true, v.TrackTransition);         // __ftol
            return true;
        }
        return false;
    }

    /// <summary>Camera::Track @0057AB00 (TRCK with an agent): StopTracking, the new agent and arguments, the check
    /// position = the view's, not inside; a creature remembers it (+0xCF4); SetTrackMetaRoom. RemoteCamera::Track
    /// @0057FD20 passes transition 0. <paramref name="cam"/> null = the main camera.</summary>
    public void Track(MainCamera? cam, Agent a, int xpct, int ypct, int style, int transition)
    {
        var v = cam ?? Main;
        if (v == null) return;
        if (v.Remote) transition = 0;
        StopTracking(v);
        (v.Track, v.TrackXPct, v.TrackYPct, v.TrackStyle) = (a.Id, xpct, ypct, style);
        (v.TrackCheckX, v.TrackCheckY, v.TrackInRect, v.TrackTransition) = (v.X, v.Y, false, transition);
        if (w.BodyOf(a.Id) is { } b) b.BeingTracked = true;
        v.TrackMetaroom = MetaRoomAtCentre(v, a);
    }

    /// <summary>Camera::StopTracking @0057AFC0: a tracked creature forgets it, the handle is cleared.</summary>
    public void StopTracking(MainCamera? cam = null)
    {
        if ((cam ?? Main) is not { } v) return;
        if (v.Track != 0 && w.BodyOf(v.Track) is { } b) b.BeingTracked = false;
        v.Track = 0;
    }
}
