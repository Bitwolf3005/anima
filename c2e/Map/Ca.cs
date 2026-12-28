namespace Anima.C2E.Map;

/// <summary>The rooms' CAs (Map's CA functions, Agent::HandleCA): the navigable CAs (the smells) are a standing field, as in
/// the engine (Map::AlterCAEmission @0051B550/@0051BAB0, Map::GetRoomProperty @00519E80): an agent that emits adds
/// 10 x gain x amount to its room, and each door passes on that times both rooms' diffusion and the door's permeability
/// (100 here); a room reads 1 - 1/(E+1). Nothing fades or mixes over time. Checked live in Docking Station: a
/// new emitter of 0.5 at CA 6 raised its room's E by 4.96 (gain 0.99) and each room further on by 0.64 of that. The other
/// CAs (light, heat, ...) move one index every second tick (<see cref="UpdateMapCa"/>). The rooms, doors, rates and phase
/// are the map's and stay on the world.</summary>
public sealed class Automata(C2EWorld w)
{
    /// <summary>Map::UpdateCurrentCAProperty @0051A590, called every second tick (World::TaskSwitcher @0051F630), updates
    /// one CA index in turn, skipping the navigable ones (HandleCa in each agent's update) but still counting them: light
    /// and heat too, phase from the map's save.</summary>
    public void Update()
    {
        if (w.Tick % 2 == 1) UpdateMapCa((int)((w.CaPhase0 + w.Tick / 2) % 20));
    }

    /// <summary>One Map::UpdateCurrentCAProperty @0051A590 on a DS map, for CA <paramref name="ca"/>,
    /// at the engine's precision (x87 at 53 bits: doubles inside, float where it stores). Navigable
    /// CAs (the smells) are left alone. Each room (UpdateRoomCA @0051CB30): target f = 1 - 1/(in + 1)
    /// from its input (below 0 counts as 0), rate = gain if the value is at most f, else loss;
    /// new = rate f + (1 - rate) value; the value and the input go to 0. Then each link (Map +41d8),
    /// then each door between two rooms (Map +41f4), in list order (UpdateDoorCA @0051CBA0):
    /// k = sqrtdiff_a sqrtdiff_b, A += ((float)(1 - k) new_a + (new_a + new_b) / 2 k) wA, B alike.
    /// Last each room adds (1 - its weight sum, Room +1cc) new. Checked against two saves of
    /// norn-clear (<c>terrarium ca</c>). The engine also shifts the value into two history slots
    /// (Room +124, +174); nothing here reads them.</summary>
    public void UpdateMapCa(int ca)
    {
        if (IsNavigable(ca)) return;
        var rooms = w.Rooms;
        int n = rooms.Count;
        Span<float> nw = stackalloc float[n];
        for (int i = 0; i < n; i++)
        {
            var r = rooms[i];
            // the room's history first: +0x174 = +0x124, +0x124 = +0xD4 (before UpdateRoomCA)
            r.CaPrev2[ca] = r.CaPrev[ca];
            r.CaPrev[ca] = r.Ca[ca];
            var rt = Rate(r.Type, ca);
            double input = r.CaInput < 0f ? 0.0 : r.CaInput;
            double f = 1.0 - 1.0 / (input + 1.0);
            double rate = r.Ca[ca] <= f ? rt.Gain : rt.Loss;
            nw[i] = (float)((1.0 - rate) * r.Ca[ca] + rate * f);
            r.Ca[ca] = 0f;
            r.CaInput = 0f;
        }
        foreach (var d in w.CaDoors)
        {
            Room ra = rooms[d.A], rb = rooms[d.B];
            double k = (double)Rate(ra.Type, ca).SqrtDiff * Rate(rb.Type, ca).SqrtDiff;
            float omk = (float)(1.0 - k);
            double a = nw[d.A], b = nw[d.B], mix = (a + b) * 0.5 * k;
            ra.Ca[ca] = (float)(((double)omk * a + mix) * d.WA + ra.Ca[ca]);
            rb.Ca[ca] = (float)(((double)omk * b + mix) * d.WB + rb.Ca[ca]);
        }
        for (int i = 0; i < n; i++)
            rooms[i].Ca[ca] = (float)((1.0 - rooms[i].WSum) * nw[i] + rooms[i].Ca[ca]);
    }

    /// <summary>Map +5b24 this tick: the CA index Map::UpdateCurrentCAProperty updates next (set in RunTick).</summary>
    internal int Index;

    /// <summary>Agent::HandleCA @0048F0C0, in the agent's own update right after its movement (Agent::Update
    /// @0048F260, also with an invalid position), on a DS map. State 1, a navigable CA (the smells): when its
    /// room (vtable +0x50) is not the one its walk went into (+c3c), the old walk out (+c38/+c40 with -rate),
    /// the new one in (+c2c/+c30), so float residue stays as in DS (adding before
    /// removing gives different residue, checked live). State 1, any other CA (light, heat, ...): when the map's CA index is its CA, its rate
    /// goes into its room's input (Map::IncreaseCAInput @0051A1C0, Room +1c8); UpdateMapCa turns the input
    /// into the room's target. State 2 (SetEmission changed it, or a load): the applied walk out (+c44 and
    /// +c3c set), then +c44/+c40/+c38 take the new CA; CA -1 goes to state 0; a navigable CA walks in at
    /// its room now (+c3c, -1 off the map); then state 1. Killed: <see cref="Trash"/>.</summary>
    internal void HandleCa(Agent a)
    {
        if (a.CaState == 1)
        {
            if (!IsNavigable(a.Ca))
            {
                if (a.Ca == Index && w.AgentRoom(a) is Room src) src.CaInput += a.CaRate;
                return;
            }
            int room = w.AgentRoom(a) is Room r ? r.Id : -1;
            if (room == a.EmitRoom) return;
            if (a.EmitRoom >= 0) AlterCaEmission(a.EmitRoom, a.EmitCa, -a.EmitRate);
            if (room >= 0) AlterCaEmission(room, a.Ca, a.CaRate);
            a.EmitRoom = room;
        }
        else if (a.CaState == 2)
        {
            if (a.EmitRoom >= 0) AlterCaEmission(a.EmitRoom, a.EmitCa, -a.EmitRate);
            (a.EmitRate, a.EmitCa, a.EmitRoom) = (a.CaRate, a.Ca, -1);
            if (a.Ca == -1) { a.CaState = 0; return; }
            if (IsNavigable(a.Ca))
            {
                a.EmitRoom = w.AgentRoom(a) is Room r ? r.Id : -1;
                if (a.EmitRoom >= 0) AlterCaEmission(a.EmitRoom, a.Ca, a.CaRate);
            }
            a.CaState = 1;
        }
    }

    /// <summary>Agent::Trash @004914A0's CA step (a kill: AgentManager::KillAgent @004A1190 runs Trash at once,
    /// a KILL OWNR at the end of the agent's own update): with a state and a navigable walk applied, the walk
    /// out again.</summary>
    internal void Trash(Agent a)
    {
        if (a.CaState != 0 && a.EmitRoom >= 0) AlterCaEmission(a.EmitRoom, a.EmitCa, -a.EmitRate);
        a.EmitRoom = -1;
    }

    /// <summary>A DS load's reset of the smell field: Room::Read @00518660 zeroes each navigable CA's value, and
    /// Agent::Read @004923F0 puts an agent emitting a navigable CA back to HandleCA state 2 with
    /// nothing applied (+c38 -1, +c40 0, +c44 0, +c3c -1), so each emitter walks its smell in again in its first
    /// update (<see cref="HandleCa"/>), in update order. Also used for maps whose saved field holds a C2E save's
    /// agents that aren't in the terrarium.</summary>
    public void ClearSmellField()
    {
        ZeroSmells();
        foreach (var a in w.Agents)
            if (IsNavigable(a.Ca)) { a.CaState = 2; (a.EmitCa, a.EmitRate, a.EmitRoom) = (-1, 0f, -1); }
    }

    void ZeroSmells()
    {
        foreach (var r in w.Rooms)
            for (int k = 0; k < 20; k++)
                if (IsNavigable(k)) r.Emission[k] = r.Ca[k] = 0f;
    }

    /// <summary>CAOS CALC (Map::RecalculateAllNavigationalCAs @00519D10): the navigable CAs of every room to 0, then
    /// Agent::ForceCaAddition @0048BB10 for each agent in the engine's list order (newest first): an agent with a
    /// navigable CA (+c34) goes to HandleCA state 2 with nothing applied and HandleCA runs at once, so each walks its
    /// smell in again now.</summary>
    public void RecalculateNavigableCas()
    {
        ZeroSmells();
        var agents = w.Agents;
        for (int i = agents.Count - 1; i >= 0; i--)
        {
            var a = agents[i];
            if (a.Garbage || !IsNavigable(a.Ca)) continue;
            (a.CaState, a.EmitCa, a.EmitRate, a.EmitRoom) = (2, -1, 0f, -1);
            HandleCa(a);
        }
    }

    /// <summary>CAOS DOCA n (MapHandlers::Command_DOCA @0046C220). Groups the agents whose vtable +0x5c
    /// (Agent::GetCAIncrease @0041B2D0, which returns the CA index's bits as a float) is above 0, by CA index: that is
    /// 1..19 only (index 0 reads 0.0, -1 is NaN; the engine's 20 groups would overflow at 20). Then n times, for k = 0..19:
    /// HandleCA for the first size(group k) entries of the group of the map's current CA index (the engine mixes the two
    /// indices; we skip entries past that group's end, where the engine reads garbage), then one
    /// UpdateCurrentCAProperty. The index goes up by 20 per pass, so it ends where it started.</summary>
    public void DoCa(int n)
    {
        var groups = new List<Agent>[20];
        for (int k = 0; k < 20; k++) groups[k] = new List<Agent>();
        var agents = w.Agents;
        for (int i = agents.Count - 1; i >= 0; i--)
        {
            var a = agents[i];
            if (!a.Garbage && a.Ca > 0 && a.Ca < 20) groups[a.Ca].Add(a);
        }
        int saved = Index;
        for (int pass = 0; pass < n; pass++)
            for (int k = 0; k < 20; k++)
            {
                for (int j = 0; j < groups[k].Count; j++)
                    if (j < groups[Index].Count) HandleCa(groups[Index][j]);
                UpdateMapCa(Index);
                Index = (Index + 1) % 20;
            }
        Index = saved;
    }

    /// <summary>Map::AlterCAEmission(int, int, float) @0051B550: EMIT amount x the room's gain, x 10,
    /// walked 30 steps from room <paramref name="room"/> (the terrarium's index). DS has no
    /// "Super Navigable CA Indices" in its catalogue, so AlterSuperCAEmission never runs.</summary>
    public void AlterCaEmission(int room, int ca, float rate)
    {
        var r = w.Rooms[room];
        float e = (float)((double)Rate(r.Type, ca).Gain * rate);
        WalkEmission(r, ca, (float)(10.0 * e), 30, null);
        foreach (var x in w.Rooms) x.Ca[ca] = RoomSmell(x.Emission[ca]);   // the room reads 1 - 1/(E + 1)
    }

    /// <summary>Map::GetRoomProperty @00519E80 on a DS map: (float)(1 - 1/(E + 1)) at x87 precision, one rounding.</summary>
    public static float RoomSmell(float e) => e < 0 ? 0f : (float)(1.0 - 1.0 / ((double)e + 1.0));

    static readonly double K01 = 0.01f;                      // the engine's float 0.01 (@005AE6D8)

    /// <summary>Map::AlterCAEmission @0051BAB0, from its disassembly (x87 at 53 bits: doubles inside,
    /// float where it stores). The room gets e. With depth left: each of its links but the one it
    /// came by passes on diff_o diff_r strength e 0.01 with one step less; then a chain through the
    /// left doors (Room +1ec), as far as depth goes and the door is open, each step passing on
    /// diff_next perm diff_prev 0.01 of the step before, and each chain room's links (but the one
    /// the walk came by) passing on diff_t diff_prev strength v 0.01 with the depth left there.
    /// The engine uses the room the chain came from (diff_prev), not the chain room itself, for
    /// those links. Then the same to the right (+1f0). Rooms reached more than one way get each.</summary>
    void WalkEmission(Room r, int ca, float e, int depth, CaDoor? cameBy)
    {
        var rooms = w.Rooms;
        var doors = w.CaDoors;
        r.Emission[ca] = (float)((double)e + r.Emission[ca]);
        if (depth == 0) return;
        depth--;
        double dr = Rate(r.Type, ca).Diff;
        foreach (int li in r.Links)
        {
            var l = doors[li];
            if (l == cameBy) continue;
            var o = rooms[l.A == r.Id ? l.B : l.A];
            WalkEmission(o, ca, (float)((double)Rate(o.Type, ca).Diff * dr * l.Perm * e * K01), depth, l);
        }
        for (int side = 0; side < 2; side++)
        {
            Room cur = r;
            float v = e;
            int n = depth;
            bool go = true;
            while (go)
            {
                int next = side == 0 ? cur.LeftRoom : cur.RightRoom, perm = side == 0 ? cur.LeftPerm : cur.RightPerm;
                if (next < 0 || perm == 0) break;
                var nx = rooms[next];
                double dp = Rate(cur.Type, ca).Diff, dn = Rate(nx.Type, ca).Diff;
                v = side == 0 ? (float)(dn * perm * dp * K01 * v) : (float)((double)perm * dn * dp * K01 * v);
                nx.Emission[ca] = (float)((double)v + nx.Emission[ca]);
                if (n != 0)
                    foreach (int li in nx.Links)
                    {
                        var l = doors[li];
                        if (l == cameBy) continue;
                        var t = rooms[l.A == nx.Id ? l.B : l.A];
                        WalkEmission(t, ca, (float)((double)Rate(t.Type, ca).Diff * dp * l.Perm * v * K01), n, l);
                    }
                go = n != 0;
                n--;
                cur = nx;
            }
        }
    }

    /// <summary>The CA rates of a room type: the map's own table (Map +4224, the same numbers as
    /// !map.cos). Map::GetCARates @0051A100: a type outside 0..15 or a CA outside 0..19 reads type 0's CA 0.</summary>
    (float Gain, float Loss, float Diff, float SqrtDiff) Rate(int type, int ca) =>
        type >= 0 && type < 16 && ca >= 0 && ca < 20 ? w.CaRates[type * 20 + ca] : w.CaRates[0];

    /// <summary>The navigable CAs (<see cref="NavigableCa"/>, the map's table).</summary>
    public static bool IsNavigable(int ca) => NavigableCa.Is(ca);
}
