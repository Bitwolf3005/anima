using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterVehicles()
    {
        vm.Float("RELY", m => { var a = Rel(m); var b = Rel(m); return (float)((float)b.CentreY - (float)a.CentreY); });
        // OBST @00454330: TARG tested first, then the direction; TARG's GetDistanceToObstacle with its RNGE
        vm.Float("OBST", m =>
        {
            var a = T(m);
            int dir = m.FetchInt();
            return (float)w.Bodies.ObstacleDistance(a, dir, S(m).A.Range);
        });
        vm.Command("NEW: VHCL", m => New(m, false, true));
        vm.Command("CABN", m =>                          // @00452ED0: left top right bottom, relative to the agent
        {
            float l = m.FetchInt(), t = m.FetchInt(), r = m.FetchInt(), b = m.FetchInt();
            var c = V(m);
            (c.Left, c.Top, c.Right, c.Bottom) = (l, t, r, b);
        });
        // CABP @00453370: +0xCE0, then SetPlane(0, GetPlane(0)) → Vehicle::SetPlane @004BBAE0 re-planes the passengers
        vm.Command("CABP", m => { int p = m.FetchInt(); V(m).Plane = p; var a = T(m); w.Placement.ChangePhysicalPlane(a, a.Plane); });
        vm.Int("CABP", m => V(m).Plane);
        vm.Command("CABW", m => { int n = m.FetchInt(); V(m).Capacity = n; });
        vm.Command("CABV", m => { int n = m.FetchInt(); V(m).Cabv = n; });
        vm.Int("CABV", m => V(m).Cabv);
        // CABL/CABR/CABB/CABT @00452FF0 / @004530D0 / @004531B0 / @00453290: the cabin edge, __ftol (truncated)
        vm.Int("CABL", m => (int)V(m).Left); vm.Int("CABR", m => (int)V(m).Right);
        vm.Int("CABB", m => (int)V(m).Bottom); vm.Int("CABT", m => (int)V(m).Top);
        vm.Command("SPAS", m => { var v = m.FetchAgent(); var p = m.FetchAgent(); Vof(v); GetPassenger(v!, p); });
        // GPAS f g s rect @004BBD00: every agent of that classifier in the cabin (rect 1) or the vehicle's box (0),
        // not carried by anyone and not the vehicle itself (FindByAreaAndFGS: overlap of bounding boxes)
        vm.Command("GPAS", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt(), rect = m.FetchInt();
            var c = V(m);
            var me = T(m);
            var (l, t, r, b) = rect == 1 ? (me.X + c.Left, me.Y + c.Top, me.X + c.Right, me.Y + c.Bottom) : (me.X, me.Y, me.X + me.W, me.Y + me.H);
            foreach (var o in h.FindByFgs(f, g, s).ToList())
            {
                var a = C2ECaos.A(o);
                if (a == me || a.Carrier != 0 || a.Id == C2EWorld.HandId) continue;
                if (a.X <= r && l <= a.X + a.W && a.Y <= b && t <= a.Y + a.H) GetPassenger(m.Target!, o);
            }
        });
        // DPAS f g s @004BBF60 and RPAS vehicle passenger @004BC060: TryToBeDropped(vehicle, 0, 0, true), at once
        vm.Command("DPAS", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var me = T(m);
            foreach (long id in V(m).Passengers.ToList())
                if (w.Get(id) is Agent a && (f == 0 || a.Family == f) && (g == 0 || a.Genus == g) && (s == 0 || a.Species == s))
                    w.Carrying.DropPassenger(me, a);
        });
        vm.Command("RPAS", m =>
        {
            var v = m.FetchAgent(); var p = m.FetchAgent();
            Vof(v);
            if (p != null) w.Carrying.DropPassenger(C2ECaos.A(v!), C2ECaos.A(p));
        });
        // EPAS f g s ... NEXT @00453650: the passengers of OWNR's vehicle that match, in boarding order
        vm.Command("EPAS", m =>
        {
            int next = m.ReadI32();
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var c = Vof(m.Owner);
            var found = c.Passengers.Select(id => w.Get(id)).OfType<Agent>()
                .Where(a => !a.Garbage && (f == 0 || a.Family == f) && (g == 0 || a.Genus == g) && (s == 0 || a.Species == s))
                .Select(a => (ICaosAgent)h.Of(a)).ToList();
            GeneralHandlers.EnumAgents(m, next, found);
        });

        // GMAP x y @0046DCC0: Map::GetMetaRoomIDForPoint, -1 outside the map
        vm.Int("GMAP", m => { float x = m.FetchFloat(), y = m.FetchFloat(); return w.Map.MetaRoomIdAt(x, y, out int id) ? id : -1; });
    }

    // --- vehicles (Vehicle.obj, AgentHandlers Command_CABN..EPAS). Run error 0x16 when TARG (or SPAS's
    // first agent) is not a vehicle. CABV (the cabin room) is the room ROOM reports for a passenger (C2EWorld.AgentRoomId).
    Cabin V(CaosMachine m) => S(m).A.Vehicle ?? throw new CaosRunError(0x16, "TARG is not a vehicle");
    Cabin Vof(ICaosAgent? a) => (a as ScriptedAgent)?.A.Vehicle ?? throw new CaosRunError(0x16, "not a vehicle");
    // SPAS @00453510 → Vehicle::GetPassenger @004BBEF0: messages 14 (stop holding hands) and 4 (pick up) from the
    // vehicle, through the queue; the pickup itself is C2EWorld.ScriptPickup (Agent::TryToBePickedUp)
    void GetPassenger(ICaosAgent vehicle, ICaosAgent? p)
    {
        if (p is not ScriptedAgent sp || !sp.Alive) return;
        h.World.WriteMessage(sp, vehicle, 14, new CaosVar(), new CaosVar(), 0);
        h.World.WriteMessage(sp, vehicle, 4, new CaosVar(), new CaosVar(), 0);
    }
}
