using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.Creatures;

/// <summary>What creatures sense of other agents: Agent::CanHear, CanSee and CanTouch, the stimulus broadcast over them,
/// and SensoryFaculty's nearest-creature and sight searches. The <see cref="ICreatureHost"/> calls
/// stay on the world and forward here.</summary>
public sealed class AgentSenses(C2EWorld w)
{
    /// <summary>SensoryFaculty::GetNearestCreatureOrPointer @00446700. Limit (float) visual range + 1.5;
    /// each creature in collection order that the owner CanSee (agent vtable +0x68) whose
    /// |GetPosition x − own x| (top-left x only) is strictly under the limit becomes the best and
    /// the new limit; then the pointer, with no CanSee test, wins if strictly nearer.</summary>
    public long NearestCreatureOrPointer(Creature c)
    {
        var me = w.Get(c.State.Self);
        if (me == null) return 0;
        long best = 0;
        float limit = (float)(w.RangeOf(me) + 1.5), x = (float)me.X;
        foreach (var o in w.CollectionCreatures)
            if (w.Get(o.State.Self) is Agent a && w.CanSee(me.Id, a.Id) && MathF.Abs(x - (float)a.X) < limit)
            { limit = MathF.Abs(x - (float)a.X); best = a.Id; }
        if (w.Get(C2EWorld.HandId) is Agent h && MathF.Abs(x - (float)h.X) < limit) best = h.Id;
        return best;
    }

    /// <summary>Agent::CanHear @00491920 (Stimulus::Process, receivers 0): never itself (+0x2A4); both centres
    /// (vtable +0x44 GetCentre) must have a metaroom id from Map::GetMetaRoomIDForPoint and the same one,
    /// and (float dx)² + (float dy)² ≤ range² with the listener's RNGE (+0xC50) on x87.</summary>
    public bool CanHear(Agent listener, Agent speaker)
    {
        if (listener == speaker) return false;
        float lx = (float)(listener.X + listener.W * 0.5), ly = (float)(listener.Y + listener.H * 0.5);
        float sx = (float)(speaker.X + speaker.W * 0.5), sy = (float)(speaker.Y + speaker.H * 0.5);
        if ((!w.Map.MetaRoomIdAt(lx, ly, out int a) || !w.Map.MetaRoomIdAt(sx, sy, out int b) || a != b)) return false;
        double r = w.RangeOf(listener), dx = (double)sx - lx, dy = (double)sy - ly;
        return dx * dx + dy * dy <= r * r;
    }

    /// <summary>Agent::CanTouch @00491BD0 (Stimulus::Process, receivers 2): never itself; the two boxes (position
    /// +0xBCC/+0xBD0, size +0xC60/+0xC64, floats) overlap, edges included.</summary>
    public bool CanTouch(Agent listener, Agent sender)
    {
        if (listener == sender) return false;
        float lx = (float)listener.X, ly = (float)listener.Y, lw = (float)listener.W, lh = (float)listener.H;
        float sx = (float)sender.X, sy = (float)sender.Y, sw = (float)sender.W, sh = (float)sender.H;
        return lx <= sw + sx && sx <= lw + lx && ly <= sh + sy && sy <= lh + ly;
    }

    /// <summary>Stimulus::Process @00433FF0 for receivers 0-2 (URGE SHOU/SIGN/TACT): with a valid sender the noun
    /// becomes its category (w.GetCategoryIdOfAgent), then each creature of the collection, in order, that hears
    /// (CanHear), sees (CanSee, vtable +0x68) or touches (CanTouch) the sender gets the stimulus.</summary>
    public void Broadcast(Stimulus st)
    {
        var from = st.From != 0 ? w.Get(st.From) : null;
        if (from != null) st.Noun = w.GetCategoryIdOfAgent(st.From);
        if (from == null) return;           // engine: GetAgentReference of an invalid sender throws (not modelled)
        foreach (var o in w.CollectionCreatures.ToList())
        {
            if (w.Get(o.State.Self) is not Agent oa) continue;
            bool hit = st.Type switch
            {
                0 => CanHear(oa, from),
                1 => w.CanSee(o.State.Self, from.Id),
                _ => CanTouch(oa, from),
            };
            if (hit) o.Stimulate(st);
        }
    }

    internal static double Dist(Agent a, Agent b)
    {
        double dx = a.CentreX - b.CentreX, dy = a.CentreY - b.CentreY;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>SensoryFaculty::DistanceToNearestCreature @004455F0 (disasm): limit = (float)(own visual range + 1);
    /// each creature in collection order that the owner CanSee (vtable +0x68; never itself), of sex
    /// <paramref name="sex"/> (0 = any, LifeFaculty+0x44) and genus <paramref name="genus"/> (0 = any, classifier
    /// byte), whose |GetPosition x − own x| (top-left x only, x87) is strictly under the limit becomes the new limit
    /// (stored as float). Returns the limit.</summary>
    public double DistanceToNearestCreature(Creature c, int sex, int genus)
    {
        var me = w.Get(c.State.Self);
        if (me == null) return (float)(w.VisualRange + 1.0);
        float limit = (float)(w.RangeOf(me) + 1.0), x = (float)me.X;
        foreach (var o in w.CollectionCreatures)
            if (w.Get(o.State.Self) is Agent a && w.CanSee(me.Id, a.Id)
                && (sex == 0 || o.Life.Sex == sex) && (genus == 0 || a.Genus == genus))
            {
                double d = Math.Abs((double)x - (float)a.X);
                if (d < limit) limit = (float)d;
            }
        return limit;
    }

    /// <summary>CanSee with the viewer's range (<see cref="C2EWorld.RangeOf"/>).</summary>
    public bool CanSee(long viewer, long agent, double range)
    {
        var v = w.Get(viewer);
        var a = w.Get(agent);
        if (v == null || a == null || v == a) return false;
        {
            // Agent::CanSee @00491A60: GetCentre to GetCentre (float), out of range if r² < d²
            // (x87 double), then Map::CanPointSeePoint with the viewer's perm (+0xC08)
            float vx = (float)(v.X + v.W * 0.5), vy = (float)(v.Y + v.H * 0.5);
            float ax = (float)(a.X + a.W * 0.5), ay = (float)(a.Y + a.H * 0.5);
            double r = range, dx = (double)ax - vx, dy = (double)ay - vy;
            if (r * r < dx * dx + dy * dy) return false;
            if (!w.Map.CanPointSeePoint(vx, vy, ax, ay, v.Perm, out bool seen) || !seen) return false;
        }
        // SkeletalCreature::CanSee @004278C0 (Agent::CanSee has no attribute test): the target
        // not invisible (TestAttributes 0x10), its WhereShouldCreaturesPressMe y (vtable +0x60) within
        // [y - h, y + 2h] of the viewer (Agent +0xBD0 y, +0xC64 height), and both in the same root vehicle
        if (v.Kind != Kind.Creature) return true;
        if ((a.Attr & 16) != 0) return false;
        float py = w.TrackPoint(a.Id).Y, top = (float)v.Y, h = (float)v.H;
        if (py < (double)top - h || (double)h + h + top < py) return false;
        return RootVehicle(a) == RootVehicle(v);
    }

    /// <summary>Agent::GetRootVehicle @0048B9E0: up the carriers (GetCarrier) to the first vehicle without
    /// attr 512 (open-air cabin); 0 if there is none.</summary>
    internal long RootVehicle(Agent a)
    {
        for (var h = w.Get(a.Carrier); h != null; h = w.Get(h.Carrier))
            if (C2EWorld.IsVehicle(h) && (h.Attr & 512) == 0) return h.Id;
        return 0;
    }

    public long[] FindBySight(long viewer)
    {
        var l = new List<long>();
        foreach (var a in w.Agents) if (!a.Garbage && w.CanSee(viewer, a.Id)) l.Add(a.Id);
        return l.ToArray();
    }
}
