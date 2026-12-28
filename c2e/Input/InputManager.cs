namespace Anima.C2E.Input;

/// <summary>InputManager (App+0xB8): the event buffer the host fills between ticks, the last mouse position, the three
/// past positions for MOVX/MOVY, and the keys held. The world reads it (HandleInputEvents, camera edge scroll) and
/// empties it at the end of the tick (SysFlushEventBuffer). No back-reference: plain state.</summary>
public sealed class InputManager
{
    /// <summary>One buffered event {type, +4, +8, +0xC}. MainWindowProc @00477D70 adds them between ticks: 1 key down
    /// (+4 virtual key), 2 key up, 0x40 char (+4), 4 mouse move, 8 down, 0x10 up (+4 +8 client x y, +0xC button 1 left /
    /// 2 right / 4 middle), 0x20 wheel (+0xC signed delta, ±120 a notch); each ORs its type into the pending mask
    /// (+0x10). HandleMessages runs UpdateApp, then SysFlushEventBuffer @0055E850 empties both.</summary>
    public readonly record struct Event(int Type, int X, int Y, int B);
    readonly List<Event> _events = new();
    public IReadOnlyList<Event> Pending => _events;
    /// <summary>+0x10: the OR of the pending events' types (Agent::Update tests IMSK against it).</summary>
    public int Mask { get; private set; }

    /// <summary>+0x14/+0x18: the client position of the last mouse move, down or up (0 at start; not saved).</summary>
    public int MouseX, MouseY;
    // +0x1C index, +0x24/+0x34 three past positions (zeros from the ctor @0055E6E0)
    int _ring;
    readonly int[] _histX = new int[3], _histY = new int[3];

    /// <summary>KEYD (IntegerRV_KEYD @00464770 → InputManager::IsKeyDown → GlobalIsKeyDown, the host's live state): here
    /// the keys the page reported down and not yet up (approx: not the OS's async state).</summary>
    public readonly HashSet<int> KeysDown = new();

    /// <summary>One event for the next tick (SysAdd*Event). <paramref name="x"/>/<paramref name="y"/> are client
    /// (screen) coordinates; see <see cref="C2EWorld.WorldToScreen"/>.</summary>
    public void Add(int type, int x = 0, int y = 0, int b = 0)
    {
        _events.Add(new(type, x, y, b));
        Mask |= type;
        if (type is 4 or 8 or 0x10) { MouseX = x; MouseY = y; }   // SysAddMouseMove/Down/UpEvent: +0x14/+0x18
        if (type == 1) KeysDown.Add(x);
        if (type == 2) KeysDown.Remove(x);
    }

    /// <summary>SysFlushEventBuffer @0055E850: the ring index steps (0..2), the current position goes in, the buffer and
    /// the pending mask empty.</summary>
    public void Flush()
    {
        _ring = _ring + 1 > 2 ? 0 : _ring + 1;
        _histX[_ring] = MouseX;
        _histY[_ring] = MouseY;
        Drop();
    }

    /// <summary>The buffer only (the host drops events while the world doesn't tick).</summary>
    public void Drop() { _events.Clear(); Mask = 0; }

    /// <summary>MOVX/MOVY (FloatRV_MOVX @00464820 → InputManager::GetMouseVX @0055F7C0, VY alike): the position less the
    /// oldest of the three past ones, times (float)(1/3), in screen pixels a tick.</summary>
    public float MouseVX => (float)((MouseX - _histX[(_ring + 1) % 3]) * (1.0 / 3));
    public float MouseVY => (float)((MouseY - _histY[(_ring + 1) % 3]) * (1.0 / 3));
}
