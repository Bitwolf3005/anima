using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

/// <summary>Native message boxes for RuntimeErrorDialog @00560D60 (its text and answers: <see cref="Anima.C2E.Caos.RunErrorDialog"/>) and ErrorDialog, shown on the world thread: the world
/// waits, as DS does.</summary>
static unsafe class ErrorDialog
{
    /// <summary><see cref="WorldRequests.AskError"/>: ErrorDialog's three buttons, its captions as in the engine.</summary>
    internal static int AskError(string where, string message) =>
        Math.Max(0, Show($"Error in {where}", message, new[] { (0, "Continue"), (1, "Quit"), (2, "Brutal Abort") }));

    internal static int Show(string title, string message, (int Id, string Label)[] buttons)
    {
        var strings = new List<IntPtr>();
        byte* Utf8(string s) { var p = Marshal.StringToCoTaskMemUTF8(s); strings.Add(p); return (byte*)p; }
        var data = stackalloc SDL_MessageBoxButtonData[buttons.Length];
        for (int i = 0; i < buttons.Length; i++)
            data[i] = new SDL_MessageBoxButtonData { buttonID = buttons[i].Id, text = Utf8(buttons[i].Label.Replace("&", "")) };
        var box = new SDL_MessageBoxData
        {
            flags = SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title = Utf8(title), message = Utf8(message),
            numbuttons = buttons.Length, buttons = data,
        };
        int chosen = -1;
        if (!SDL_ShowMessageBox(&box, &chosen)) Console.Error.WriteLine($"message box: {SDL_GetError()}");
        foreach (var p in strings) Marshal.FreeCoTaskMem(p);
        return chosen;
    }
}
