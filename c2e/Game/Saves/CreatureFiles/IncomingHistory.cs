using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Game;

/// <summary>A CreatureHistory read from a GLST chunk (or any history record of a DS archive), not yet in the store.</summary>
public sealed class IncomingHistory
{
    public string Name = "", S34 = "";
    public int Gender, Genus, Mutations, Crossovers, Variant;
    public bool X44, WarpVeteran;
    public readonly List<(LifeEventType Type, string Mon1, string Mon2, HistoryStore.LifeEventInfo Info)> Events = new();

    /// <summary>From the record SaveFile reads (keys as in <see cref="CreatureFileSave.History"/>).</summary>
    public static IncomingHistory Of(SaveFile.Rec h)
    {
        static int I(object? v) => (int)v!;
        static string S(object? v) => (string)v!;
        var r = new IncomingHistory
        {
            Name = S(h["name"]), S34 = S(h["s34"]), Gender = I(h["gender"]), Genus = I(h["genus"]), Mutations = I(h["mutations"]),
            Crossovers = I(h["crossovers"]), Variant = I(h["variant"]), X44 = I(h["x44"]) != 0, WarpVeteran = I(h["warp_veteran"]) != 0,
        };
        foreach (var o in (List<object?>)h["events"]!)
        {
            var e = (SaveFile.Rec)o!;
            r.Events.Add(((LifeEventType)I(e["type"]), S(e["mon1"]), S(e["mon2"]), new HistoryStore.LifeEventInfo
            {
                Wtik = (uint)I(e["world_tick"]), Tage = I(e["age_ticks"]), Rtim = I(e["real_time"]), Cage = I(e["stage"]),
                Utxt = S(e["user_text"]), Foto = S(e["photo"]), Wnam = S(e["world_name"]), Wuid = S(e["world_uid"]),
                Netu = S(e["network_user"]), X84 = I(e["x84"]) != 0, S88 = S(e["s88"]),
            }));
        }
        return r;
    }
}
