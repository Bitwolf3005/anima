// Standalone host: the terrarium in process, in an SDL3 window. WorldStart (Start.cs) sets the world up;
// this presents it: a simple view from DS's main camera, and the music through the core mixer.
// Usage: dotnet run --project anima/host -- [--help] [--game DIR] [--worlds DIR] ... [--shot FILE.bmp] [--seconds N] [--room ID]
// [--do FILE]: scripted input (HostWindow.Script.cs). With --worlds DIR the world switcher loads, saves and quits.
// --room: start the camera in that metaroom.
// Mouse and keys go into the world (HostWindow.Input.cs); the host's own: arrows scroll (as DS), Tab next metaroom,
// Ctrl+Space pause, Ctrl+Q quit.
// --shot: after --seconds (default 3) save the picture, print what was heard, and quit.
using System.Diagnostics;
using Anima.Engine;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

public static class Program
{
    /// <summary>Android: the bottom edge, in window pixels, of the screen part not covered by the on-screen keyboard
    /// or the nav bar; 0 = nothing covered. The activity sets it on its UI thread.</summary>
    public static int VisibleBottom;

    /// <summary>The host's entry, also called by the Android activity.</summary>
    public static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Anima.C2E.Files.NoInstallException e) { Console.Error.WriteLine(e.Message); return 2; }
    }

    static int Run(string[] args)
    {
        string? shot = null, todo = null;
        double seconds = 3;
        int? room = null;
        double? tps = null;
        float? fps = null;
        bool saver = false, saverConfig = false;
        int? saverTicks = null;
        int? audioRate = null, audioQueue = null, passDelay = null;
        var rest = new List<string>();
        foreach (var a in args)             // Windows' screen saver switches, kept for its launcher (HostWindow.ScreenSaver.cs)
            if (a is "/p" or "-p") return 0;      // the preview: nothing to show
            else if (a is "/s" or "-s") saver = true;
            else if (a is "/c" or "-c") saverConfig = true;
            else rest.Add(a);

        var start = new WorldStart();
        var options = start.Options(new CommandOptions("host", "the DS world in an SDL3 window"))
            .Value("--shot", "FILE.bmp", "after --seconds save the picture, print what was heard, and quit", v => shot = Path.GetFullPath(v))
            .Value("--seconds", "N", "with --shot: when to take it (default 3)",
                   v => seconds = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
            .Value("--do", "FILE", "scripted input (HostWindow.Script.cs)", v => todo = Path.GetFullPath(v))
            .Int("--room", "start the camera in that metaroom", v => room = v)
            .Flag("--screensaver", "run as the screen saver (Windows: /s): full screen, topmost, a mouse move ends it", () => saver = true)
            .Flag("--saver-config", "the screen saver's settings run (Windows: /c)", () => saverConfig = true)
            .Int("--saver-ticks", "with --screensaver: the ticks in which a mouse move ends the saver (default 10 as DS)", v => saverTicks = v)
            .Value("--tps", "N", "ticks per second (default: the world's rate, 20 or BUZZ; 0 = as fast as possible)",
                   v => tps = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
            .Value("--fps", "N", "frames per second (default 20 as DS; 0 = every pass, as fast as possible)",
                   v => fps = float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))
            .Int("--audio-rate", "output rate in Hz (default 22050 as DS)", v => audioRate = v)
            .Int("--audio-queue", "ms of sound kept queued (default 150)", v => audioQueue = v)
            .Int("--pass-delay", "ms the window thread sleeps between passes (default 10)", v => passDelay = v);
        if (options.Parse(rest.ToArray()) is int code) return code;
        start.Setup.ScreenSaver(saver, saverConfig);

        var worldThread = start.Open();
        worldThread.TicksPerSecond = tps;
        if (fps is float f) worldThread.Loop.FrameRate = f;
        var defaults = new HostSettings();
        var settings = new HostSettings { AudioRate = audioRate ?? defaults.AudioRate, AudioQueueMs = audioQueue ?? defaults.AudioQueueMs,
                                          PassDelayMs = passDelay ?? defaults.PassDelayMs };
        var host = new HostWindow(worldThread, settings) { music = start.Music, bodyArt = start.BodyArt, fitFrame = start.Setup.Window == null, dialogs = todo == null && shot == null,
                                            screenSaver = saver };
        if (saverTicks is int st) host.killerTicks = st;
        if (host.dialogs) worldThread.Requests.AskError = ErrorDialog.AskError;
        if (todo != null) host.Do(todo);
        return host.Run(shot, seconds, room);
    }
}
