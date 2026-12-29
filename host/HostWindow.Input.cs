// The window's mouse and keyboard into the world, through the world's input calls (C2EWorld.PlayerInput.cs). Events arrive on the
// window thread; everything that touches the world is queued to the world thread.
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

sealed unsafe partial class HostWindow
{
    // world thread only: the mouse's place in the picture, and the view it was last put in
    (float X, float Y)? mouse;
    (int Left, int Top) handView;

    /// <summary>Queue for the world thread; a failure is printed, not lost.</summary>
    void Send(Action<C2EWorld> act) => worldThread.Invoke(() => { act(worldThread.World); return true; })
        .ContinueWith(t => Console.Error.WriteLine($"input: {t.Exception!.InnerException}"),
                      TaskContinuationOptions.OnlyOnFaulted);

    static (double X, double Y) WorldAt(C2EWorld w, float sx, float sy) =>
        w.Cameras.Main is { } v ? (v.Rect[0] + sx, v.Rect[1] + sy) : (sx, sy);

    /// <summary>Moves the hand under the mouse and returns that world place.</summary>
    (double X, double Y) PointAt(C2EWorld w, float sx, float sy)
    {
        mouse = (sx, sy);
        var (x, y) = WorldAt(w, sx, sy);
        if (w.Cameras.Main is { } v) handView = (v.Rect[0], v.Rect[1]);
        w.Pointer.Move(x, y);
        return (x, y);
    }

    /// <summary>From Present: a scroll with the mouse still moves the hand along, as DS's pointer stays put on
    /// screen.</summary>
    void FollowView(C2EWorld w)
    {
        if (mouse is var (sx, sy) && w.Cameras.Main is { } v && handView != (v.Rect[0], v.Rect[1])) PointAt(w, sx, sy);
    }

    void MouseMoved(float sx, float sy) => Send(w =>
    {
        var (x, y) = PointAt(w, sx, sy);
        w.MouseInput(4, x, y);
    });

    void MouseButton(byte button, bool down, float sx, float sy)
    {
        int b = button switch { 1 => 1, 3 => 2, 2 => 4, _ => 0 };   // SDL left, right, middle → Windows' bits
        if (b == 0) return;
        Button(b, down, sx, sy, (SDL_GetModState() & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
    }

    /// <summary>Button bit b (1 left, 2 right, 4 middle) down or up at a screen place, for the mouse and touch.</summary>
    void Button(int b, bool down, float sx, float sy, bool shift)
    {
        Send(w =>
        {
            var (x, y) = PointAt(w, sx, sy);
            w.MouseInput(down ? 8 : 0x10, x, y, b);
            // DS's pointer acts when the button goes down; the throw is its own MOVX (screen px a tick)
            if (down && b != 4) w.HandButton(b == 1, shift, w.Input.MouseVX);
        });
    }

    void Wheel(float notches, float sx, float sy)
    {
        if (notches == 0) return;
        Send(w =>
        {
            var (x, y) = PointAt(w, sx, sy);
            w.MouseInput(0x20, x, y, notches > 0 ? 120 : -120);
        });
    }

    /// <summary>A key goes down. The host keeps Ctrl+Q (quit, true), Ctrl+Space (pause) and Tab (next metaroom; it
    /// reaches the world too); arrows scroll unless a focused entry part takes them.</summary>
    bool KeyDown(SDL_Keycode key, SDL_Keymod mod)
    {
        bool ctrl = (mod & SDL_Keymod.SDL_KMOD_CTRL) != 0, alt = (mod & SDL_Keymod.SDL_KMOD_ALT) != 0;
        if (touch) TouchKey(key);
        if (ctrl && !alt && key == SDL_Keycode.SDLK_Q) return true;
        if (ctrl && !alt && key == SDL_Keycode.SDLK_SPACE) { Send(_ => worldThread.Running = !worldThread.Running); return false; }
        if (VirtualKey(key) is not { } vk) return false;

        // the characters TranslateMessage makes that SDL's text input does not
        int? ch = vk is 8 or 9 or 13 or 27 ? vk : ctrl && !alt && vk is >= 'A' and <= 'Z' ? vk - 64 : null;
        string? clipboard = ch == 22 ? SDL_GetClipboardText() : null;
        if (key == SDL_Keycode.SDLK_TAB) NextMetaroom();
        Send(w => w.KeyInput(vk, null, ch, clipboard));   // the arrows scroll from Present (KeyScroll)
        return false;
    }

    void KeyUp(SDL_Keycode key)
    {
        if (VirtualKey(key) is { } vk) Send(w => w.KeyInput(null, vk, null));
    }

    void Typed(byte* utf8)
    {
        if (Marshal.PtrToStringUTF8((IntPtr)utf8) is not { } text) return;
        Send(w =>
        {
            foreach (char c in text)
                if (c <= 0xFF) w.KeyInput(null, null, c);
        });
    }

    /// <summary>The window lost the keyboard: no key up will come, so let go of what is held.</summary>
    void ReleaseKeys() => Send(w =>
    {
        foreach (int vk in w.Input.KeysDown.ToList()) w.KeyInput(null, vk, null);
    });

    /// <summary>SDL's key code → the Windows virtual-key code DS sees (US layout for the punctuation).</summary>
    static int? VirtualKey(SDL_Keycode key)
    {
        int k = (int)key;
        if (k is >= 'a' and <= 'z') return k - 32;
        if (k is >= '0' and <= '9' or ' ' or 8 or 9 or 13 or 27) return k;
        if (key is >= SDL_Keycode.SDLK_F1 and <= SDL_Keycode.SDLK_F12) return 0x70 + (k - (int)SDL_Keycode.SDLK_F1);
        if (key is >= SDL_Keycode.SDLK_KP_1 and <= SDL_Keycode.SDLK_KP_9) return 0x61 + (k - (int)SDL_Keycode.SDLK_KP_1);
        return key switch
        {
            SDL_Keycode.SDLK_KP_0 => 0x60,
            SDL_Keycode.SDLK_KP_ENTER => 13,
            SDL_Keycode.SDLK_LEFT => 0x25, SDL_Keycode.SDLK_UP => 0x26,
            SDL_Keycode.SDLK_RIGHT => 0x27, SDL_Keycode.SDLK_DOWN => 0x28,
            SDL_Keycode.SDLK_LSHIFT or SDL_Keycode.SDLK_RSHIFT => 0x10,
            SDL_Keycode.SDLK_LCTRL or SDL_Keycode.SDLK_RCTRL => 0x11,
            SDL_Keycode.SDLK_LALT or SDL_Keycode.SDLK_RALT => 0x12,
            SDL_Keycode.SDLK_PAGEUP => 0x21, SDL_Keycode.SDLK_PAGEDOWN => 0x22,
            SDL_Keycode.SDLK_END => 0x23, SDL_Keycode.SDLK_HOME => 0x24,
            SDL_Keycode.SDLK_INSERT => 0x2D, SDL_Keycode.SDLK_DELETE => 0x2E,
            _ => k switch
            {
                ';' => 0xBA, '=' => 0xBB, ',' => 0xBC, '-' => 0xBD, '.' => 0xBE, '/' => 0xBF, '`' => 0xC0,
                '[' => 0xDB, '\\' => 0xDC, ']' => 0xDD, '\'' => 0xDE, _ => null,
            },
        };
    }
}
