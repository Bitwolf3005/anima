using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>The creature history: life events added and read through the world's HistoryStore.</summary>
public sealed partial class C2EWorld
{
    /// <summary>The creature history records (<see cref="Creatures.HistoryStore"/>).</summary>
    public HistoryStore HistoryStore => _historyStore ??= new(this);
    HistoryStore? _historyStore;

    /// <summary>CreatureHistory::AddEvent (see <see cref="HistoryStore.AddLifeEvent"/>), broadcast on.</summary>
    public void AddLifeEvent(string moniker, LifeEventType type, string mon1, string mon2) =>
        HistoryStore.AddLifeEvent(moniker, type, mon1, mon2, true);

    public (LifeEventType Type, string Mon1, string Mon2)? GetLifeEvent(string moniker, int index) =>
        Histories.TryGetValue(moniker, out var l) && index >= 0 && index < l.Count ? l[index] : null;

    /// <summary>The event list half of a new event (<see cref="Histories"/>).</summary>
    internal void AddEventToList(string moniker, LifeEventType type, string mon1, string mon2)
    {
        if (!Histories.TryGetValue(moniker, out var l)) Histories[moniker] = l = new();
        l.Add((type, mon1, mon2));
    }
}
