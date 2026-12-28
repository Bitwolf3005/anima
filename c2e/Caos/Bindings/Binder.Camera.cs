using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterCamera()
    {
        // @00461E90: Camera::GetTrackAgent of +0x60 or the main camera
        vm.Agent("TRCK", m => (Cam(m) ?? w.Cameras.Main) is { Track: not 0 } v && w.Get(v.Track) is { Garbage: false } ? h.Of(v.Track) : null);
        vm.Int("WOLF", m => { int a = m.FetchInt(), b = m.FetchInt(); return w.EorWolf(a, b); });                          // App::EorWolfValues
        // --- the main camera; remote cameras (SCAM) only where noted
        vm.Command("META", m => { int id = m.FetchInt(), x = m.FetchInt(), y = m.FetchInt(); int t = m.FetchInt(); w.Cameras.Meta(Cam(m), id, x, y, t); }); // @0046C570
        vm.Int("META", m => w.Cameras.MetaOf(Cam(m)));                      // @0046D530
        // ZOOM @00461E50: +0x60 only (vtable +0x2C RemoteCamera::ZoomBy); the main camera ignores it
        vm.Command("ZOOM", m =>
        {
            int d = m.FetchInt(), x = m.FetchInt(), y = m.FetchInt();
            if (Cam(m) is { } c) c.ZoomBy(d, x, y, c.ScreenW, c.ScreenH);
        });
        vm.Int("CMRX", m => (Cam(m) ?? w.Cameras.Main)?.ViewCentre.x ?? 0);   // @00462060: Camera::GetViewCentre (+0x60 or main)
        vm.Int("CMRY", m => (Cam(m) ?? w.Cameras.Main)?.ViewCentre.y ?? 0);   // @004620A0
        vm.Int("WNDL", m => Wnd(m)[0]);
        vm.Int("WNDT", m => Wnd(m)[1]);
        vm.Int("WNDR", m => Wnd(m)[2]);
        vm.Int("WNDB", m => Wnd(m)[3]);
        vm.Int("WNDW", m => Wnd(m)[2] - Wnd(m)[0]);
        vm.Int("WNDH", m => Wnd(m)[3] - Wnd(m)[1]);
        vm.Command("WDOW", m => w.FullScreenToggle = true);           // @004627C0: App+0x15, acted on between ticks
        vm.Int("WDOW", m => w.FullScreen ? 1 : 0);                    // @004627D0: DisplayEngine+0x58 == 1
        vm.Int("MUTE", m => { int and = m.FetchInt(), eor = m.FetchInt(); int r = w.Mute & and ^ eor; w.Mute = r & 3; return r; }); // @00462DF0
        // STRK latency track @00462E60 → World::TriggerTrack @0051FE50 (music only; see MusicState.Track)
        vm.Command("STRK", m =>
        {
            int latency = m.FetchInt(); string track = m.FetchString();
            w.MusicState.TriggerTrack(latency, track);
        });
        // SNAP file x y width height zoom @004620E0: a temporary remote camera on the rect (x - w/2, y - h/2, w, h) renders
        // once and is saved as a sprite in the world directory (Camera::SaveAsSpriteFile), then World::MarkFileCreated
        // @00522E40 (off the attic list) and the camera is removed; zoom is fetched, unused. Without a renderer or
        // My Worlds no file is written.
        vm.Command("SNAP", m =>
        {
            string name = m.FetchString();
            int x = m.FetchInt(), y = m.FetchInt(), width = m.FetchInt(), height = m.FetchInt(); m.FetchInt();
            if (width is <= 0 or > 4096 || height is <= 0 or > 4096 || w.Photographer is not { } shoot) return;
            h.Files.WritePhoto(name, width, height, shoot(x - width / 2, y - height / 2, width, height));
        });
        // SAVE @00466C40 only sets App+0 (save requested); the app loop writes the world between ticks, nothing in
        // the simulation changes. With My Worlds (host --worlds) the host writes our .world file and the C2E save
        // (SaveBuild.SaveTo); headless runs write no files: a counted no-op, reported in run.json.
        vm.Command("SAVE", m =>
        {
            if (h.Files.Worlds.Root != null) h.Files.Worlds.PendingSave = true;
            else m.World.CountDeferred(m.Script, "SAVE");
        });
        // VOLM @00471660: 0 sound manager, 1 MIDI player (nothing kept: the r-value gives 0), 2 music, (v + 10000) * 1e-4
        vm.Command("VOLM", m =>
        {
            int which = m.FetchInt(), v = m.FetchInt();
            if (which == 0) w.SfxVolume = v;
            else if (which == 2) w.MusicState.Volume =(float)((v + 10000) * 1e-4);
        });
        // VOLM r-value @004716F0: 0 the sound volume; 2 ftol(music * 10000 - 10000), 0 if above 0, at least -10000; else 0
        vm.Int("VOLM", m =>
        {
            int which = m.FetchInt();
            if (which == 0) return w.SfxVolume;
            if (which != 2) return 0;
            int v = (int)((double)w.MusicState.Volume * 10000.0 - 10000.0);
            return v > 0 ? 0 : Math.Max(v, -10000);
        });
        vm.Command("CMRP", m => { int x = m.FetchInt(), y = m.FetchInt(), p = m.FetchInt(); w.Cameras.CameraTo(Cam(m), x, y, p, true); });  // @004619D0
        vm.Command("CMRA", m => { int x = m.FetchInt(), y = m.FetchInt(), p = m.FetchInt(); w.Cameras.CameraTo(Cam(m), x, y, p, false); }); // @004618D0
        vm.Command("CMRT", m =>                                     // @00461910: TARG's centre (Agent::GetCentre), ROUNDed
        {
            _ = m.Target;   // invalid TARG = error 7, before the fetch
            int p = m.FetchInt();
            var a = T(m);
            w.Cameras.CameraTo(Cam(m), (int)MathF.Round((float)a.CentreX), (int)MathF.Round((float)a.CentreY), p, true);
        });
    }

    // WNDT/WNDB/WNDL/WNDR/WNDW/WNDH @00461EC0..@00462010: Camera::GetViewArea (+0x34) of +0x60 or the main camera
    int[] Wnd(CaosMachine m) => (Cam(m) ?? w.Cameras.Main)?.Rect ?? new int[4];
}
