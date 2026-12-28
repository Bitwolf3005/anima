namespace Anima.C2E.World;

/// <summary>The player's input from a host's window: keys, the mouse for IMSK, and the
/// hand's buttons. World thread only.</summary>
public sealed partial class C2EWorld
{
    /// <summary>The keyboard: a virtual-key code down → KeyboardFocus.KeyDown (RawKey), a character →
    /// TypeChar (SendChar; clipboard: the text for Ctrl+V). True: a focused entry part used it.</summary>
    public bool KeyInput(int? down, int? up, int? ch, string? clipboard = null)
    {
        // every key also goes into the input buffer (MainWindowProc adds it whether or not a part has the focus):
        // IMSK events 73 / 74 / 79 next tick. Up only buffers.
        bool taken = false;
        if (down is { } d) { Input.Add(1, d); taken = Focus.KeyDown(d); }
        if (up is { } u) Input.Add(2, u);
        if (ch is { } c)
        {
            Input.Add(0x40, c);
            taken |= Focus.TypeChar(c, clipboard);
        }
        return taken;
    }

    /// <summary>The mouse for IMSK: type 4 move, 8 down, 0x10 up, 0x20 wheel at a world place; b: button
    /// 1/2/4 or the wheel delta. Buffered as DS's client coordinates (WorldToScreen) for the next tick's events 75-78.</summary>
    public void MouseInput(int type, double x, double y, int b = 0)
    {
        var (sx, sy) = WorldToScreen(x, y);
        Input.Add(type, sx, sy, type == 4 ? 0 : b);
    }

    /// <summary>The hand's left or right button, where the hand is. PointerAgent::ScanInputEvents @004ABED0: MOUS bit 1
    /// makes the left button pick up/drop, bit 0 makes the right one click (3 swaps them). vx: the throw, world px a
    /// tick. False: it did nothing.</summary>
    public bool HandButton(bool left, bool shift, double vx)
    {
        if (left ? (Pointer.MouseClicks & 2) == 0 : (Pointer.MouseClicks & 1) != 0)
        {
            // the click: buttons, activate 1, or a creature's pat/slap by where it is clicked
            string? sent = Pointer.LeftClick();
            if (sent == null) return false;
            Note($"the hand clicks {sent}");
            return true;
        }
        // read when message 4 is delivered next tick (PickupHoldsHands: Shift picks a norn up)
        Carrying.ShiftDown = shift;
        return Pointer.RightClick(vx);
    }
}
