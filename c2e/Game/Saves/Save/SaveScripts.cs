using Anima.C2E.Caos;
using System.Globalization;
using System.Text.Json;
using static Anima.C2E.Game.BlankRecords;
using static Anima.C2E.Game.CreatureFileSave;
using static Anima.C2E.Game.CreatureSave;
using static Anima.C2E.Game.PartsSave;
using static Anima.C2E.Game.SaveFile;
using static Anima.C2E.Game.SaveRecords;
using static Anima.C2E.Game.WorldSave;

namespace Anima.C2E.Game;

/// <summary>The MacroScript records, one per script: the scriptorium and the machines running it share them.</summary>
public sealed class SaveScripts
{
    readonly Dictionary<MacroScript, Ref> made = new(ReferenceEqualityComparer.Instance);

    readonly Dictionary<(string, long, int), Ref> slots = new();

    /// <summary>The one record of an agent's image or a part's remote camera, shared by all that point at it; empty
    /// until the agent's record is built.</summary>
    public Ref Slot(string kind, long agent, int part = 0) =>
        slots.TryGetValue((kind, agent, part), out var r) ? r : slots[(kind, agent, part)] = new Ref(new Rec(), true);

    /// <summary>Slots something points at that no record has filled.</summary>
    public IEnumerable<(string Kind, long Agent, int Part)> Unfilled => slots.Where(s => s.Value.Target!.Count == 0).Select(s => s.Key);

    public Ref Of(MacroScript s)
    {
        if (made.TryGetValue(s, out var r)) return r;
        return made[s] = New("MacroScript",
            ("version", 0), ("classifier", new List<object?> { s.Family, s.Genus, s.Species, s.Event }),
            ("lock_count", s.LockCount), ("code", s.Code),
            ("debug", New("DebugInfo", ("source", s.Source),
                ("address_to_source", s.AddressMap.Select(p => (object?)new List<object?> { p.Address, p.Source }).ToList()))));
    }
}
