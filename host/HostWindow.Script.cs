// --do FILE: scripted input for checks without a person. Each line is "SECONDS command", SECONDS from the start:
//   click X Y | rclick X Y | move X Y | mdown X Y | mup X Y | wheel NOTCHES X Y | type TEXT | key NAME (SDL key name) | shot FILE.bmp | caos SRC | quit
// X, Y are picture pixels. It calls the same handlers as the window's events; caos runs SRC in the world, as injected.
using System.Globalization;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

sealed unsafe partial class HostWindow
{
    Queue<(double At, string Command, string Text)> script = new();

    public void Do(string path) => script = new(File.ReadLines(path)
        .Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')
        .Select(l => l.Split(' ', 3))
        .Select(p => (double.Parse(p[0], CultureInfo.InvariantCulture), p[1], p.Length > 2 ? p[2] : ""))
        .OrderBy(s => s.Item1));

    /// <summary>Window thread: the lines that are due. True: quit.</summary>
    bool Scripted(double now, int w, int h, uint[] frame)
    {
        while (script.Count > 0 && script.Peek().At <= now)
        {
            var (_, command, rest) = script.Dequeue();
            (float X, float Y) At()
            {
                var p = rest.Split(' ');
                return (float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture));
            }
            switch (command)
            {
                case "move": { var (x, y) = At(); MouseMoved(x, y); break; }
                case "click":
                case "rclick":
                {
                    var (x, y) = At();
                    byte button = command == "click" ? (byte)1 : (byte)3;
                    MouseMoved(x, y); MouseButton(button, true, x, y); MouseButton(button, false, x, y);
                    break;
                }
                case "mdown":
                case "mup": { var (x, y) = At(); MouseMoved(x, y); MouseButton(2, command == "mdown", x, y); break; }
                case "wheel":
                {
                    var p = rest.Split(' ');     // NOTCHES X Y
                    Wheel(float.Parse(p[0], CultureInfo.InvariantCulture), float.Parse(p[1], CultureInfo.InvariantCulture), float.Parse(p[2], CultureInfo.InvariantCulture));
                    break;
                }
                case "type":
                    fixed (byte* p = Encoding.UTF8.GetBytes(rest + "\0")) Typed(p);
                    break;
                case "down": KeyDown(SDL_GetKeyFromName(rest), SDL_Keymod.SDL_KMOD_NONE); break;   // held until "up"
                case "up": KeyUp(SDL_GetKeyFromName(rest)); break;
                case "key":
                    var key = SDL_GetKeyFromName(rest);
                    if (KeyDown(key, SDL_Keymod.SDL_KMOD_NONE)) return true;
                    KeyUp(key);
                    break;
                case "shot": SaveBmp(Path.GetFullPath(rest), w, h, frame); Console.WriteLine($"shot {rest}"); break;
                case "caos":
                    Console.WriteLine($"caos: {worldThread.Invoke(() => worldThread.World.Caos is { } c ? new Anima.C2E.Caos.CaosMachine(c.World).Inject(rest) : "no CAOS world").Result}");
                    break;
                case "quit": return true;
                default: Console.Error.WriteLine($"--do: unknown command {command}"); break;
            }
        }
        return false;
    }
}
