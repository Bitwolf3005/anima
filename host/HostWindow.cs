using System.Diagnostics;
using Anima.C2E.Caos;
using Anima.Engine;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

sealed unsafe partial class HostWindow(WorldThread worldThread, HostSettings settings)
{

    // world thread -> window thread
    readonly object gate = new();
    Scene? scene;

    // world thread only: the music
    readonly Mixer mixer = new(settings.AudioRate);
    readonly Mixer effects = new(settings.AudioRate);       // its own: a music track change stops all of `mixer`
    readonly Dictionary<(MngFile, int), Sample> waves = new();
    readonly Dictionary<string, Voice> loops = new();
    readonly List<(Voice Voice, double Volume, double Pan)> sounds = new();
    int track;
    SDL_AudioStream* stream;
    long mixed, loud, heard;
    volatile int windowW, windowH;      // the window's size once it exists (0 before)
    C2EWorld? shown;                    // the last world given to Attach
    readonly Renderer renderer = new(worldThread);
    public BodySprites? bodyArt { get => renderer.BodyArt; set => renderer.BodyArt = value; }
    int flipAsked;                      // under gate, with the scene that follows the change
    /// <summary>Off for scripted runs (--do, --shot), which answer Stop Script like a run without a window.</summary>
    public bool dialogs;
    volatile bool fullScreen;           // WDOW: the world's flag, applied by the window thread
    public MusicHost? music;            // null: none
    readonly Stopwatch musicClock = Stopwatch.StartNew();
    double nextMusic;
    public bool fitFrame;               // no --window: the inside size comes from this machine's window frame

    /// <summary>The host's hooks on a world it shows: the first before the world thread starts, each one a LOAD brings
    /// from WorldSession.Loaded (world thread, between ticks). Agent ids start again, and the old world's sounds end
    /// with it; full screen is app state: it outlives a LOAD, and starts from user.cfg.</summary>
    void Attach(C2EWorld w)
    {
        if (shown != null) { w.FullScreen = shown.FullScreen; music?.Reset(); }
        else if (dialogs && UserSettings() is { } cfg) w.FullScreen = cfg.Get("FullScreen", 0) == 1;
        if (shown == null && screenSaver) w.FullScreen = true;
        shown = w;
        if (dialogs && w.Caos?.World is { } cw) cw.AskRunError = (a, s, e) => RunErrorDialog.Ask(cw, a, s, e, ErrorDialog.Show);
        renderer.Forget(); mixer.StopAll(); loops.Clear(); sounds.Clear(); track = 0; handView = default;
        effects.StopAll();
        if (stream != null && w.Caos is { } caos) w.Sounds.Manager = new SoundManager(caos.Files.SoundPath, effects);
    }

    /// <summary>WorldThread.Frame: on the world thread, 20 times a second.</summary>
    void Present()
    {
        var w = worldThread.World;
        Music(w);
        if (ticks < killerTicks) ticks++;
        // DS's 800x600 mode, scaled to the desktop's (HostSettings.FullScreenW); on Android always, as the app owns the screen
        fullScreen = w.FullScreen || OperatingSystem.IsAndroid();
        if (fullScreen) w.Cameras.ResizeWindow(HostSettings.FullScreenW, HostSettings.FullScreenH);
        else if (windowW > 0) w.Cameras.ResizeWindow(windowW, windowH);     // also after LOAD: the new world takes this window
        w.Cameras.KeyScroll();
        FollowView(w);
        // touch: the on-screen keyboard is for an entry part in view (DS parks its closed agent help, which keeps the
        // focus, far off the map)
        if (touch)
            entryFocused = w.Focus.Entry() is var (a, _, _) && w.Cameras.Rect is { } r
                           && a.X >= r[0] && a.X < r[2] && a.Y >= r[1] && a.Y < r[3];

        int left = 0, top = 0, width = HostSettings.FullScreenW, height = HostSettings.FullScreenH;
        int screenW = width, screenH = height;
        if (w.Cameras.Main is { } v) (left, top, width, height, screenW, screenH) = (v.Rect[0], v.Rect[1], v.W, v.H, v.ScreenW, v.ScreenH);
        var bg = w.Cameras.CurrentBackground;

        var s = new Scene(w.Tick, worldThread.Running, left, top, width, height, bg?.Name, bg?.X ?? 0, bg?.Y ?? 0, screenW, screenH, renderer.Collect(w, left, top));
        lock (gate)
        {
            scene = s;
            if (w.ScreenTransition != 0) (flipAsked, w.ScreenTransition) = (w.ScreenTransition, 0);
        }
    }

    /// <summary>The MusicManager, stepped 20 times a second of wall time (catching up a little), and its output as
    /// mixer voices.</summary>
    void Music(C2EWorld w)
    {
        if (music == null) return;
        for (double now = musicClock.Elapsed.TotalSeconds; now >= nextMusic; )
        {
            nextMusic = Math.Max(nextMusic + 0.05, now - 0.2);
            music.Step(w.MusicState.Track, w.MusicState.Mood, w.MusicState.Threat);
        }
        var m = music.Take();
        if (m.Track != track) { mixer.StopAll(); loops.Clear(); sounds.Clear(); track = m.Track; }
        double scale = m.Fade * w.MusicState.Volume;
        int master = w.MusicState.Master;

        Sample? Wave(int i)
        {
            if (i < 0 || i >= m.File.Waves.Count) return null;
            if (!waves.TryGetValue((m.File, i), out var s)) waves[(m.File, i)] = s = Sample.FromMngWave(m.File.Waves[i]);
            return s;
        }
        void Level(Voice voice, double volume, double pan) =>
            voice.Set(Math.Max(-10000, Mixer.ConvertVolume(volume * scale) + master), Mixer.ConvertPan(pan));

        sounds.RemoveAll(x => x.Voice.Done);
        foreach (var x in sounds) Level(x.Voice, x.Volume, x.Pan);
        foreach (var l in m.Loops)
        {
            if (!loops.TryGetValue(l.Layer, out var voice))
            {
                if (Wave(l.Wave) is not { } s) continue;
                loops[l.Layer] = voice = mixer.Play(s, 0, 0, loop: true);
            }
            Level(voice, l.Volume, l.Pan);
        }
        foreach (var p in m.Plays)
            if (Wave(p.Wave) is { } s)
            {
                var voice = mixer.Play(s, 0, 0, delaySeconds: p.Delay);
                Level(voice, p.Volume, p.Pan);
                sounds.Add((voice, p.Volume, p.Pan));
            }
    }

    /// <summary>Keep HostSettings.AudioQueueMs queued. Without a device nothing is mixed.</summary>
    void Feed()
    {
        if (stream == null) return;
        var buf = new short[2 * settings.AudioBlock];
        var fx = new short[buf.Length];
        while (SDL_GetAudioStreamQueued(stream) < settings.AudioQueueBytes)
        {
            mixer.Mix(buf);
            effects.Mix(fx);
            for (int i = 0; i < buf.Length; i++)
            {
                if (fx[i] != 0) heard++;
                buf[i] = (short)Math.Clamp(buf[i] + fx[i], short.MinValue, short.MaxValue);
            }
            mixed += buf.Length / 2;
            foreach (short x in buf) if (x != 0) loud++;
            fixed (short* p = buf) SDL_PutAudioStreamData(stream, (IntPtr)p, buf.Length * 2);
        }
    }

    public int Run(string? shot, double seconds, int? room)
    {
        // Android: SDL asks for any orientation for a resizable window, over the manifest's landscape lock
        if (OperatingSystem.IsAndroid()) SDL_SetHint(SDL_HINT_ORIENTATIONS, "LandscapeLeft LandscapeRight");
        // touch: our own gestures (HostWindow.Touch.cs), not SDL's fingers-as-mouse
        if (touch) SDL_SetHint(SDL_HINT_TOUCH_MOUSE_EVENTS, "0");
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        { Console.Error.WriteLine($"SDL_Init: {SDL_GetError()}"); return 1; }
        // Audio on its own: a machine with no sound backend (no PulseAudio/PipeWire library) still gets the window.
        if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO))
            Console.Error.WriteLine($"audio: {SDL_GetError()}; running without sound");
        else
        {
            var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 2, freq = settings.AudioRate };
            stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, IntPtr.Zero);
            if (stream == null) Console.Error.WriteLine($"audio: {SDL_GetError()}");
            else SDL_ResumeAudioStreamDevice(stream);
        }

        var session = worldThread.Requests;     // the session's hooks; a LOAD's world gets them before its scripts (OpenWorld)
        session.Progress = new ProgressBar(renderer.ShowProgress);
        session.Photographer = (x, y, width, height) => renderer.Photograph(worldThread.World, x, y, width, height);
        session.Attach(worldThread.World);
        Attach(worldThread.World);
        worldThread.Session.Loaded = w => Attach((C2EWorld)w);
        worldThread.Frame = () => { Present(); Feed(); };
        worldThread.Ended = r =>
        {
            if (r == WorldRequest.Quit) Console.WriteLine("QUIT");
            if (!OperatingSystem.IsAndroid()) Environment.Exit(r == WorldRequest.Quit ? 0 : -1);
            // Android: the window loop ends and Main returns, so SDL's activity finishes as it expects
            var quit = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_QUIT };
            SDL_PushEvent(&quit);
        };
        if (OperatingSystem.IsAndroid()) WatchLifecycle();
        new Thread(worldThread.Run) { IsBackground = true, Name = "world" }.Start();
        if (room is int id) worldThread.Invoke(() => { worldThread.World.Cameras.SetMetaRoom(id, -1, -1, false); return true; });

        SDL_Window* win = null; SDL_Renderer* ren = null; SDL_Texture* tex = null;
        uint[] frame = Array.Empty<uint>();
        int w = 0, h = 0;
        var clock = Stopwatch.StartNew();
        double nextTitle = 0;
        bool isFull = false;

        bool running = true;
        while (running)
        {
            SDL_Event e;
            ScreenKiller();
            while (SDL_PollEvent(&e))
            {
                if (ren != null) SDL_ConvertEventToRenderCoordinates(ren, &e);   // the mouse, when full screen scales
                switch (e.Type)
                {
                    case SDL_EventType.SDL_EVENT_QUIT: running = false; break;
                    case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
                        if (!isFull) (windowW, windowH) = (e.window.data1, e.window.data2);
                        break;
                    case SDL_EventType.SDL_EVENT_MOUSE_MOTION: MouseMoved(e.motion.x, e.motion.y); break;
                    case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                        MouseButton(e.button.button, true, e.button.x, e.button.y); break;
                    case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                        MouseButton(e.button.button, false, e.button.x, e.button.y); break;
                    case SDL_EventType.SDL_EVENT_MOUSE_WHEEL: Wheel(e.wheel.y, e.wheel.mouse_x, e.wheel.mouse_y); break;
                    case SDL_EventType.SDL_EVENT_KEY_DOWN: if (KeyDown(e.key.key, e.key.mod)) running = false; break;
                    case SDL_EventType.SDL_EVENT_KEY_UP: KeyUp(e.key.key); break;
                    case SDL_EventType.SDL_EVENT_TEXT_INPUT: Typed(e.text.text); break;
                    case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST: ReleaseKeys(); break;
                    case SDL_EventType.SDL_EVENT_FINGER_DOWN or SDL_EventType.SDL_EVENT_FINGER_UP
                        or SDL_EventType.SDL_EVENT_FINGER_MOTION or SDL_EventType.SDL_EVENT_FINGER_CANCELED:
                        if (touch) Finger(e.Type, e.tfinger.fingerID, e.tfinger.x, e.tfinger.y, clock.Elapsed.TotalSeconds, w, h);
                        break;
                }
            }

            if (touch && win != null) TouchTick(win, clock.Elapsed.TotalSeconds);
            Scene? s;
            int asked;
            lock (gate) (s, asked, flipAsked) = (scene, flipAsked, 0);
            if (s != null)
            {
                if (asked != 0) renderer.StartFlip(asked, frame, w);// before the frame is redrawn or resized
                if (s.W != w || s.H != h)
                {
                    (w, h) = (s.W, s.H);
                    frame = new uint[w * h];
                    if (win == null)
                    {
                        SDL_Window* nw; SDL_Renderer* nr;
                        if (!SDL_CreateWindowAndRenderer(settings.Title, s.ScreenW, s.ScreenH, SDL_WindowFlags.SDL_WINDOW_RESIZABLE | (screenSaver ? SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP : 0), &nw, &nr))
                        { Console.Error.WriteLine($"window: {SDL_GetError()}"); return 1; }
                        win = nw; ren = nr;
                        bool desktop = !OperatingSystem.IsAndroid();   // Android: one full-screen surface, no frame
                        if (fitFrame && desktop) FitFrame(win, s.ScreenW, s.ScreenH);
                        if (fitFrame && dialogs && desktop) PlaceWindow(win);
                        SDL_SetRenderVSync(ren, 1);
                        if (desktop) SDL_StartTextInput(win);       // on Android this opens the on-screen keyboard
                    }
                    else SDL_DestroyTexture(tex);
                    tex = SDL_CreateTexture(ren, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888,
                                            SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, w, h);
                }
                if (fullScreen != isFull)
                {
                    isFull = fullScreen;
                    SDL_SetRenderLogicalPresentation(ren, isFull ? HostSettings.FullScreenW : 0, isFull ? HostSettings.FullScreenH : 0, isFull
                        ? SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX
                        : SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_DISABLED);
                    SDL_SetWindowFullscreen(win, isFull);
                }
                if (touch) FitAboveKeyboard(win, ren);
                renderer.Draw(s, frame);
                renderer.PlayFlip(frame, w, h);
                renderer.DrawProgress(frame, w, h);
                fixed (uint* p = frame) SDL_UpdateTexture(tex, null, (IntPtr)p, w * 4);
                SDL_RenderClear(ren);
                // 1:1 from the window's top left, so the mouse is in picture pixels; a smaller metaroom leaves a border
                var at = new SDL_FRect { x = 0, y = 0, w = w, h = h };
                SDL_RenderTexture(ren, tex, null, &at);
                if (touch) DrawSpeechButton(ren, h);
                SDL_RenderPresent(ren);
                if (clock.Elapsed.TotalSeconds >= nextTitle)
                {
                    nextTitle = clock.Elapsed.TotalSeconds + 0.5;
                    SDL_SetWindowTitle(win, $"{settings.Title}  tick {s.Tick}{(s.Running ? "" : "  paused")}");
                }
                if (shot != null && clock.Elapsed.TotalSeconds >= seconds)
                {
                    SaveBmp(shot, w, h, frame);
                    Console.WriteLine($"shot {shot}: {w}x{h}, tick {s.Tick}, {s.Items.Count} items ({renderer.Galleries.Count} galleries, {renderer.Galleries.Missing} missing), background {s.Background ?? "none"}; " +
                                      $"audio {mixed} frames mixed, {loud} samples not silent, {mixer.Voices} voices; effects {heard} samples not silent, {effects.Voices} voices");
                    running = false;
                }
                if (Scripted(clock.Elapsed.TotalSeconds, w, h, frame)) running = false;
            }
            SDL_Delay((uint)settings.PassDelayMs);
        }

        if (dialogs && !screenSaver && win != null) SaveWindow(win);
        // the world thread is a background thread: it ends with the process, so SDL's audio stays up until then
        if (tex != null) SDL_DestroyTexture(tex);
        if (ren != null) SDL_DestroyRenderer(ren);
        if (win != null) SDL_DestroyWindow(win);
        return 0;
    }

    Configurator? UserSettings() =>
        worldThread.World.Caos is { } caos ? GameInstall.UserSettings(caos.Files.InstallDir) : null;

    /// <summary>MainCamera::StartUp: the window opens where it was closed.</summary>
    void PlaceWindow(SDL_Window* win)
    {
        int top, left, bottom, right;
        if (UserSettings() is not { } cfg || cfg.Get("WindowLeft") == null || !SDL_GetWindowBordersSize(win, &top, &left, &bottom, &right))
            return;
        int l = cfg.Get("WindowLeft", 0), t = cfg.Get("WindowTop", 0);
        if (cfg.Get("WindowRight", 0) - l < 100 || cfg.Get("WindowBottom", 0) - t < 100) return;
        SDL_SetWindowPosition(win, l + left, t + top);
    }

    /// <summary>MainCamera::ShutDown @0057E0D0: the window's outer rect and the full screen flag go to user.cfg. A
    /// maximized window gets the fixed rect 0, 0, 806, 625. Ours keeps the old rect while full screen (DS stores what
    /// GetWindowRect says then). DS's other writes are "Display Type" (DirectDraw) and the move off the registry.</summary>
    void SaveWindow(SDL_Window* win)
    {
        if (UserSettings() is not { } cfg) return;
        var flags = SDL_GetWindowFlags(win);
        int x, y, w, h, top, left, bottom, right;
        if ((flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0)
            SetRect(0, 0, 806, 625);
        else if (!fullScreen && SDL_GetWindowPosition(win, &x, &y) && SDL_GetWindowSize(win, &w, &h)
                 && SDL_GetWindowBordersSize(win, &top, &left, &bottom, &right))
            SetRect(x - left, y - top, x + w + right, y + h + bottom);
        cfg.Set("FullScreen", fullScreen ? 1 : 0);
        try { cfg.Flush(); }
        catch (IOException e) { Console.Error.WriteLine($"user.cfg: {e.Message}"); }

        void SetRect(int l, int t, int r, int b)
        {
            cfg.Set("WindowLeft", l); cfg.Set("WindowRight", r); cfg.Set("WindowTop", t); cfg.Set("WindowBottom", b);
        }
    }

    /// <summary>user.cfg holds the window's outer rect. The core takes a fixed 16x39 frame off it (WindowClientSize, so
    /// headless results don't vary by machine); here the real frame comes off instead. The view follows through the
    /// resize event.</summary>
    static void FitFrame(SDL_Window* win, int screenW, int screenH)
    {
        int top, left, bottom, right;
        if (!SDL_GetWindowBordersSize(win, &top, &left, &bottom, &right))
        { Console.Error.WriteLine($"window borders: {SDL_GetError()}"); return; }
        int cw = screenW + 16 - left - right, ch = screenH + 39 - top - bottom;
        Console.WriteLine($"window frame: left {left}, top {top}, right {right}, bottom {bottom}; inside {cw}x{ch}");
        SDL_SetWindowSize(win, cw, ch);
    }

    void NextMetaroom() => worldThread.Invoke(() => { worldThread.World.Cameras.CycleMetaRoom(); return true; });

    static void SaveBmp(string path, int w, int h, uint[] argb)
    {
        using var o = new BinaryWriter(File.Create(path));
        o.Write("BM"u8); o.Write(54 + w * h * 4); o.Write(0); o.Write(54);
        o.Write(40); o.Write(w); o.Write(-h); o.Write((short)1); o.Write((short)32);
        for (int i = 0; i < 6; i++) o.Write(0);
        foreach (uint p in argb) o.Write(p);
    }
}
