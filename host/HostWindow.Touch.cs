// Touch on Android: fingers into the same mouse input the desktop gives. A tap is a left click, a long press picks up
// (Shift + right click, so a norn is lifted rather than led by the hand) and the lift drops, a drag of one or two fingers
// scrolls through DS's own middle-button drag. A speech-bubble button opens the on-screen keyboard for the hand's
// speech; a focused text part opens it too. Window thread only.
using SDL;
using static SDL.SDL3;

namespace Anima.Host;

sealed unsafe partial class HostWindow
{
    readonly bool touch = OperatingSystem.IsAndroid();
    volatile bool entryFocused;        // world thread writes (Present): a text part has the keyboard focus

    enum Gesture { None, Pending, Scroll, Carry, Done }
    const float Slop = 12;             // logical px a finger may wander and still tap or long-press
    const double LongPress = 0.5;      // seconds

    readonly Dictionary<SDL_FingerID, (float X, float Y)> fingers = new();
    Gesture gesture;
    SDL_FingerID first;
    (float X, float Y) start, anchor;  // where the first finger went down; the scroll's last middle-button place
    double downAt;
    bool speechOpen;

    // the speech button, in picture pixels from the bottom left
    const int BubbleX = 10, BubbleW = 44, BubbleH = 30, BubbleBottom = 14;
    int pictureH = HostSettings.FullScreenH;

    (float X, float Y) Centroid()
    {
        float x = 0, y = 0;
        foreach (var (fx, fy) in fingers.Values) { x += fx; y += fy; }
        return (x / fingers.Count, y / fingers.Count);
    }

    void Finger(SDL_EventType type, SDL_FingerID id, float x, float y, double now, int w, int h)
    {
        if (h > 0) pictureH = h;
        switch (type)
        {
            case SDL_EventType.SDL_EVENT_FINGER_DOWN:
                fingers[id] = (x, y);
                if (fingers.Count == 1)
                {
                    (gesture, first, start, downAt) = (Gesture.Pending, id, (x, y), now);
                    MouseMoved(x, y);
                }
                else if (gesture == Gesture.Pending) StartScroll(Centroid());
                else if (gesture == Gesture.Scroll) Reanchor();
                break;

            case SDL_EventType.SDL_EVENT_FINGER_MOTION:
                if (!fingers.ContainsKey(id)) break;
                fingers[id] = (x, y);
                if (gesture == Gesture.Pending && Math.Abs(x - start.X) + Math.Abs(y - start.Y) > Slop) StartScroll(start);
                if (gesture == Gesture.Scroll) { anchor = Centroid(); MouseMoved(anchor.X, anchor.Y); }
                else if (gesture == Gesture.Carry && id == first) MouseMoved(x, y);
                break;

            default:   // up or cancelled
                if (!fingers.Remove(id)) break;
                bool up = type == SDL_EventType.SDL_EVENT_FINGER_UP;
                if (gesture == Gesture.Pending && up) Tap(x, y);
                else if (gesture == Gesture.Scroll)
                {
                    if (fingers.Count == 0) Button(4, false, anchor.X, anchor.Y, false);
                    else Reanchor();
                }
                else if (gesture == Gesture.Carry && id == first) Drop(x, y);
                if (gesture is Gesture.Pending or Gesture.Carry) gesture = Gesture.Done;
                if (fingers.Count == 0) gesture = Gesture.None;
                break;
        }
    }

    /// <summary>The drag begins: the middle button goes down where the scroll starts, then follows the fingers.</summary>
    void StartScroll((float X, float Y) at)
    {
        gesture = Gesture.Scroll;
        anchor = at;
        Button(4, true, at.X, at.Y, false);
        anchor = Centroid();
        MouseMoved(anchor.X, anchor.Y);
    }

    /// <summary>A finger joined or left the scroll: its centre jumps, so the drag restarts there.</summary>
    void Reanchor()
    {
        Button(4, false, anchor.X, anchor.Y, false);
        anchor = Centroid();
        Button(4, true, anchor.X, anchor.Y, false);
    }

    void Tap(float x, float y)
    {
        if (x >= BubbleX && x < BubbleX + BubbleW && y >= pictureH - BubbleBottom - BubbleH && y < pictureH - BubbleBottom)
        {
            speechOpen = !speechOpen;
            return;
        }
        Button(1, true, x, y, false);
        Button(1, false, x, y, false);
    }

    /// <summary>The lift after a long press: what the hand carries is dropped (the right click again), thrown with the
    /// finger's speed.</summary>
    void Drop(float x, float y) => Send(w =>
    {
        var (wx, wy) = PointAt(w, x, y);
        if (!w.HandCarries) return;
        w.MouseInput(8, wx, wy, 2);
        w.HandButton(false, true, w.Input.MouseVX);
        w.MouseInput(0x10, wx, wy, 2);
    });

    /// <summary>Each pass of the window loop: the long press fires once its time is up, and the on-screen keyboard
    /// follows the speech button and the text focus.</summary>
    void TouchTick(SDL_Window* win, double now)
    {
        if (gesture == Gesture.Pending && fingers.Count == 1 && now - downAt >= LongPress
            && fingers.TryGetValue(first, out var at))
        {
            gesture = Gesture.Carry;
            Button(2, true, at.X, at.Y, true);
            Button(2, false, at.X, at.Y, true);
        }

        bool want = speechOpen || entryFocused, active = SDL_TextInputActive(win);
        if (want && !active) SDL_StartTextInput(win);
        else if (!want && active) SDL_StopTextInput(win);
    }

    int fitH = HostSettings.FullScreenH;   // the logical height the picture is letterboxed into

    /// <summary>The on-screen keyboard and the nav bar that comes with it cover the bottom of the screen, and SDL's
    /// window keeps its full size. So the logical frame grows downwards by the covered part: the 800x600 picture, drawn
    /// from the top, then fills only the visible area and stays whole above them, and touches still convert.</summary>
    void FitAboveKeyboard(SDL_Window* win, SDL_Renderer* ren)
    {
        int ww, wh, bottom = Volatile.Read(ref Program.VisibleBottom);
        SDL_GetWindowSizeInPixels(win, &ww, &wh);
        int want = bottom > 0 && bottom < wh
            ? (int)Math.Ceiling((double)HostSettings.FullScreenH * wh / bottom) : HostSettings.FullScreenH;
        if (want == fitH) return;
        fitH = want;
        SDL_SetRenderLogicalPresentation(ren, HostSettings.FullScreenW, want,
                                         SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX);
    }

    /// <summary>Enter ends the hand's speech, so the keyboard closes with it.</summary>
    void TouchKey(SDL_Keycode key)
    {
        if (key is SDL_Keycode.SDLK_RETURN or SDL_Keycode.SDLK_KP_ENTER) speechOpen = false;
    }

    /// <summary>The speech button: a white bubble with a tail and three dots, over the picture.</summary>
    void DrawSpeechButton(SDL_Renderer* ren, int h)
    {
        float top = h - BubbleBottom - BubbleH;
        void Fill(float x, float y, float fw, float fh)
        {
            var r = new SDL_FRect { x = x, y = y, w = fw, h = fh };
            SDL_RenderFillRect(ren, &r);
        }
        SDL_SetRenderDrawColor(ren, 40, 40, 40, 255);
        Fill(BubbleX - 2, top - 2, BubbleW + 4, BubbleH + 4);
        Fill(BubbleX + 6, top + BubbleH, 12, 10);
        if (speechOpen) SDL_SetRenderDrawColor(ren, 255, 230, 120, 255);
        else SDL_SetRenderDrawColor(ren, 255, 255, 255, 255);
        Fill(BubbleX, top, BubbleW, BubbleH);
        Fill(BubbleX + 8, top + BubbleH, 8, 8);
        SDL_SetRenderDrawColor(ren, 40, 40, 40, 255);
        for (int i = 0; i < 3; i++) Fill(BubbleX + 10 + i * 10, top + BubbleH / 2 - 2, 4, 4);
    }
}
