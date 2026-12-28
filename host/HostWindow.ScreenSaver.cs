// DS's screen saver mode (App::ProcessCommandLine @005511F0): /s or -s runs as the saver, /c or -c as its settings run,
// /p or -p is Windows' preview, where the engine leaves before it starts (Program.Main). On any OS --screensaver and
// --saver-config do the same as /s and /c; the Windows switches stay for its screen saver launcher. The first two set an EAME
// variable for scripts (WorldSetup.Eame, before any world script); no shipped DS script reads them. The saver is full screen (App::SetUpMainView @0054E4D0) and
// topmost, and does not save its window (MainCamera::ShutDown).
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

sealed unsafe partial class HostWindow
{
    public bool screenSaver;

    /// <summary>Win32ScreenKiller: until this tick (App::Update; DS: the tenth, --saver-ticks) a mouse move ends the process.</summary>
    public int killerTicks = 10;
    volatile int ticks;
    (int X, int Y)? cursorAtStart;

    /// <summary>Win32ScreenKiller::ThreadMain @0048AEB0, polled from the window loop: the loading saver goes away as
    /// soon as the user is back. The point (400, 300) is not a move; it becomes the point compared with.</summary>
    void ScreenKiller()
    {
        if (!screenSaver || ticks >= killerTicks) return;
        float fx, fy;
        SDL_GetGlobalMouseState(&fx, &fy);
        var at = ((int)fx, (int)fy);
        if (cursorAtStart is null || at == (400, 300)) cursorAtStart = at;
        else if (at != cursorAtStart) Environment.Exit(-1);     // TerminateProcess(-1): nothing is saved
    }
}
