using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

// Android may kill the app at any time once it is off the screen, without a quit event. So when it leaves the screen
// the world stops ticking and is saved, and it goes on when it comes back. SDL sends these events from Java's UI
// thread; a watch sees them there at once, while the window thread may already be held in SDL_PollEvent.
sealed unsafe partial class HostWindow
{
    static HostWindow? watched;
    bool? runningBeforeBackground;      // world thread only: set while in the background

    void WatchLifecycle()
    {
        watched = this;
        SDL_AddEventWatch(&Lifecycle, IntPtr.Zero);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static SDLBool Lifecycle(IntPtr data, SDL_Event* e)
    {
        try
        {
            switch (e->Type)
            {
                case SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND: watched?.Background(false); break;
                case SDL_EventType.SDL_EVENT_TERMINATING: watched?.Background(true); break;
                case SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND:
                    watched?.Foreground(); break;
            }
        }
        catch (Exception x) { Console.Error.WriteLine($"lifecycle: {x}"); }
        return true;
    }

    /// <summary>Stops the ticks and saves, as a CAOS SAVE would. The save runs on the world thread; a process in the
    /// background lives on long enough for it (on a Tab A8 terrarium.world takes about 1 s, the DS save about 13 s),
    /// so only TERMINATING waits, and not past the few seconds Android allows the UI thread. A second call before
    /// <see cref="Foreground"/> does nothing.</summary>
    void Background(bool wait)
    {
        var done = worldThread.Invoke(() =>
        {
            if (runningBeforeBackground != null) return false;
            runningBeforeBackground = worldThread.Running;
            worldThread.Running = false;
            // the world switcher (Startup) has no world file and is not saved
            if (worldThread.Requests.WorldPath == null
                || worldThread.World.GameFolder?.Worlds is not { Root: not null } list) return false;
            list.PendingSave = true;
            worldThread.Session.Handle();
            return true;
        });
        Console.WriteLine("background: paused, saving");
        done.ContinueWith(t => Console.WriteLine(t.IsFaulted ? $"background: {t.Exception}" : t.Result ? "background: saved" : "background: nothing to save"));
        if (wait && !done.Wait(3000)) Console.Error.WriteLine("terminating: the save did not finish within 3 s");
    }

    void Foreground() => worldThread.Invoke(() =>
    {
        if (runningBeforeBackground is bool r) worldThread.Running = r;
        runningBeforeBackground = null;
        Console.WriteLine("foreground: running again");
        return true;
    });
}
