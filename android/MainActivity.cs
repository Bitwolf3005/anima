// The Android entry point. SDL's Java activity creates the surface and input glue, then calls Main() on its own
// thread; everything after that is the desktop host. The game data (the Docking Station and Creatures 3 folders)
// is in the app's external files folder, /sdcard/Android/data/<package>/files/; saves go there too.
using Android.App;
using Android.Content.PM;
using Org.Libsdl.App;

namespace Anima.Android;

[Activity(Label = "Anima", MainLauncher = true, Exported = true, Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
          ScreenOrientation = ScreenOrientation.SensorLandscape,
          ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.Keyboard
                               | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.UiMode)]
public class MainActivity : SDLActivity
{
    protected override string[] GetLibraries() => ["SDL3"];

    // The on-screen keyboard (and the nav bar it brings up) only covers SDL's surface, which keeps its size; the host
    // learns how much is still visible and fits the picture into that.
    protected override void OnCreate(global::Android.OS.Bundle? state)
    {
        base.OnCreate(state);
        var decor = Window!.DecorView;
        decor.ViewTreeObserver!.GlobalLayout += (_, _) =>
        {
            var r = new global::Android.Graphics.Rect();
            decor.GetWindowVisibleDisplayFrame(r);
            int bottom = r.Bottom > 0 && r.Bottom < decor.Height ? r.Bottom : 0;
            Volatile.Write(ref Anima.Host.Program.VisibleBottom, bottom);
        };
    }

    protected override void Main()
    {
        Console.SetOut(new LogWriter(false));
        Console.SetError(new LogWriter(true));
        string files = GetExternalFilesDir(null)!.AbsolutePath;
        Anima.C2E.Files.GameInstall.Default = files;
        Directory.SetCurrentDirectory(files);
        try { Console.WriteLine($"host ended: {Anima.Host.Program.Main([])}"); }
        catch (Exception e) { Console.Error.WriteLine(e.ToString()); }
    }

    // The host keeps its state in statics and the world thread runs to the process's end, so a finished activity
    // ends the process too; the next start is a fresh one. (The world was saved when the app left the screen.)
    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (IsFinishing) Java.Lang.JavaSystem.Exit(0);
    }
}
