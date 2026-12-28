namespace Anima.C2E.Caos;

/// <summary>The installed event scripts (Scriptorium). FindScript @: exact, then species 0, genus 0, family 0.</summary>
public sealed class Scriptorium
{
    readonly Dictionary<(int, int, int, int), int> scripts = [];       // classifier -> slot
    readonly List<MacroScript?> slots = [];

    /// <summary>The scripts as DS keeps and saves them (Scriptorium +8, Write @0050AE00): in install order; a replaced
    /// script keeps its slot, a zapped one leaves its slot empty. A load installs them afresh, so the gaps close.</summary>
    public IReadOnlyList<MacroScript?> Slots => slots;

    public void Add(MacroScript s)
    {
        if (scripts.TryGetValue((s.Family, s.Genus, s.Species, s.Event), out int at)) { slots[at] = s; return; }
        scripts[(s.Family, s.Genus, s.Species, s.Event)] = slots.Count;
        slots.Add(s);
    }
    public void AddEmptySlot() => slots.Add(null);
    public void Clear() { scripts.Clear(); slots.Clear(); }
    /// <summary>Scriptorium::InstallScript @00509FA0: replaces the script with that classifier, false (nothing
    /// installed) when the one there is locked (a machine is running it).</summary>
    public bool Install(MacroScript s)
    {
        if (FindExact(s.Family, s.Genus, s.Species, s.Event) is { IsLocked: true }) return false;
        Add(s);
        return true;
    }
    public MacroScript? FindExact(int f, int g, int s, int e) => scripts.TryGetValue((f, g, s, e), out int at) ? slots[at] : null;   // @0050A520
    /// <summary>Scriptorium::ZapScript @0050A3D0: false when there is no such script or a machine is running it.</summary>
    public bool Remove(int f, int g, int s, int e)
    {
        if (!scripts.Remove((f, g, s, e), out int at)) return false;
        slots[at] = null;
        return true;
    }
    public bool Zap(int f, int g, int s, int e) => FindExact(f, g, s, e) is { IsLocked: false } && Remove(f, g, s, e);
    public int Count => scripts.Count;
    public IEnumerable<MacroScript> All => slots.OfType<MacroScript>();

    public MacroScript? Find(int f, int g, int s, int e) =>
        FindExact(f, g, s, e) ?? FindExact(f, g, 0, e) ?? FindExact(f, 0, 0, e) ?? FindExact(0, 0, 0, e);

    public bool Exists(int f, int g, int s, int e) => Find(f, g, s, e) != null;
}
