using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterMap()
    {
        // FALL @00453BB0: !TARG's virtual +0x34 (taken as IsStopped, which the creature core already reads)
        vm.Int("FALL", m => w.IsStopped(T(m).Id) ? 0 : 1);

        // --- rooms and smells
        vm.Int("ROOM", m =>                              // Agent::GetRoomID: the cabin's CABV in a vehicle, else the room at the centre
        {
            var a = C2ECaos.A(m.FetchAgent() ?? throw new CaosRunError(9, "Invalid agent"));   // @0046D950: ThrowInvalidAgentHandle(9)
            return w.AgentRoomId(a);
        });
        vm.Int("RTYP", m => w.Map.RoomByCaosId(m.FetchInt())?.Type ?? -1);
        vm.Command("RTYP", m =>                          // room type: @0046CBF0 → Map::SetRoomType @00519DE0, 0x29 if no room
        {
            int r = m.FetchInt(), type = m.FetchInt();
            if (w.MapEditor.Builder?.Rooms.GetValueOrDefault(r) is not { } br) throw new CaosRunError(0x29, "invalid room");
            br.Type = type; w.MapEditor.Sync();                    // the builder holds the type
        });
        // a DS map: Map::GetRoomIDForPoint (both x edges in, floors/ceilings by their doors, a tie by angle;
        // a half-open box test would leave a sloped floor/ceiling seam out of every room); box maps keep the box test
        vm.Int("GRAP", m => { float x = m.FetchFloat(), y = m.FetchFloat();
            return w.Map.RoomAt(x, y) is Room r ? WorldMap.CaosRoomId(r) : -1; });
        // PROP r-value @0046D5E0: room < 0 → 0.0; Map::GetRoomProperty @00519E80 (invalid room or CA outside 0..19 →
        // run error 0x32): a navigable CA reads as 1 - 1/(v + 1), 0 when negative
        vm.Float("PROP", m =>
        {
            int r = m.FetchInt(), ca = m.FetchInt();
            if (r < 0) return 0f;
            if (w.Map.RoomByCaosId(r) is not { } room || ca < 0 || ca >= 20) throw new CaosRunError(0x32, "Failed to get room property");
            return room.Ca[ca];   // a navigable CA's Ca is already the smell 1 - 1/(E + 1) (GetRoomProperty @00519E80)
        });
        // HIRP @0046D9E0 / LORP @0046DA40: room, CA, criteria; room < 0 → -1; no valid room → run error 0x34 / 0x35
        vm.Int("HIRP", m => { int r = m.FetchInt(), ca = m.FetchInt(), cr = m.FetchInt();
            if (r < 0) return -1;
            if (w.Map.RoomWithCa(r, ca, cr, true, out int f) == 0) throw new CaosRunError(0x34, "HIRP: invalid room");
            return f; });
        vm.Int("LORP", m => { int r = m.FetchInt(), ca = m.FetchInt(), cr = m.FetchInt();
            if (r < 0) return -1;
            if (w.Map.RoomWithCa(r, ca, cr, false, out int f) == 0) throw new CaosRunError(0x35, "LORP: invalid room");
            return f; });
        // TORX @0046DAA0 / TORY @0046DB60: room centre (Map::GetRoomCentre @00514200 = room +3C/+40) minus TARG's top-left (vtable +38 = position, verified live);
        // room < 0 → 0. An invalid room leaves DS's local Vector2D unset (stack garbage): ours uses (0, 0).
        Num("TORX", m => { int r = m.FetchInt(); if (r < 0) return 0f;
            return (float)((w.Map.RoomByCaosId(r)?.Cx ?? 0f) - T(m).X); });
        Num("TORY", m => { int r = m.FetchInt(); if (r < 0) return 0f;
            return (float)((w.Map.RoomByCaosId(r)?.Cy ?? 0f) - T(m).Y); });
        // PROP @0046CC40 → Map::SetRoomProperty @00519E40: stored as given (no clamp); invalid room or CA → 0x2A
        vm.Command("PROP", m =>
        {
            int r = m.FetchInt(), ca = m.FetchInt();
            float v = m.FetchFloat();
            if (w.Map.RoomByCaosId(r) is not { } room || ca < 0 || ca >= 20) throw new CaosRunError(0x2a, "Failed to set room property");
            if (Automata.IsNavigable(ca)) { room.Emission[ca] = v; room.Ca[ca] = Automata.RoomSmell(v); }   // +d4 holds E
            else room.Ca[ca] = v;
        });
        // ALTR @0046D180: room -1 = TARG's room (run error 0x2C if none); a navigable CA is run error 0x2D, else
        // Map::IncreaseCAProperty @0051A140 adds and clamps to 0..1
        vm.Command("ALTR", m =>
        {
            int r = m.FetchInt(), ca = m.FetchInt();
            float d = m.FetchFloat();
            Room? room;
            if (r == -1)
            {
                var a = T(m);
                room = w.Map.RoomAt(a.CentreX, a.CentreY) ?? throw new CaosRunError(0x2c, "ALTR: TARG is in no room");
            }
            else room = w.Map.RoomByCaosId(r);
            if (Automata.IsNavigable(ca) || ca < 0 || ca >= 20 || room == null)
                throw new CaosRunError(0x2d, $"ALTR {r} {ca}");
            room.Ca[ca] = Math.Clamp(room.Ca[ca] + d, 0f, 1f);
        });
        vm.Int("WALL", m => T(m).Wall);                    // @004543C0: Agent::GetLastWallHit, +C14
        vm.Int("LEFT", _ => 0); vm.Int("RGHT", _ => 1); vm.Int("_UP_", _ => 2); vm.Int("DOWN", _ => 3);
        // @00468D80 is both _UP_ and VMJR (return 2); VMNR @00468D70 returns 0x11E (286)
        vm.Int("VMJR", _ => 2); vm.Int("VMNR", _ => 0x11E);
        // CREA @0045D3B0: AgentHandle::IsCreature @0049D260 of any agent r-value (NULL = 0)
        vm.Int("CREA", m => m.FetchAgent() is { IsCreature: true } ? 1 : 0);
        // PURE @00456AA0 / @00456AE0: PointerAgent::SetScanInputEvents(n != 1) / !GetScanInputEvents (+0xCE4); our
        // pointer always exists, so DS's no-pointer paths (no-op, -1) don't arise
        vm.Command("PURE", m => w.Pointer.ScanInput = m.FetchInt() != 1);
        vm.Int("PURE", _ => w.Pointer.ScanInput ? 0 : 1);
        vm.Command("MOUS", m => w.Pointer.MouseClicks = (byte)m.FetchInt());   // @00456A60
        // EMIT @0046D050 → Agent::SetEmission @0048F040: CA outside -1..20 → run error 0x6E; a change sets +C48 = 2
        vm.Command("EMIT", m =>
        {
            var a = T(m); int ca = m.FetchInt(); float rate = m.FetchFloat();
            if (ca < -1 || ca > 20) throw new CaosRunError(0x6e, "Invalid emit - invalid smell index");
            if (ca == a.Ca && rate == a.CaRate) return;
            a.Ca = ca; a.CaRate = rate; a.CaState = 2;
        });
        vm.Command("MAPK", _ => w.MapEditor.Reset());
        vm.Command("CALC", _ => w.Automata.RecalculateNavigableCas());
        vm.Command("DOCA", m => { int n = m.FetchInt(); w.Automata.DoCa(n); });
        vm.Command("MAPD", m => { int a = m.FetchInt(), b = m.FetchInt(); if (B().SetMapDimensions(a, b)) w.MapEditor.Sync(); });
        vm.Command("BRMI", m => { int a = m.FetchInt(), b = m.FetchInt(); B().SetIndexBases(a, b); });
        vm.Int("ADDM", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt(), mw = m.FetchInt(), mh = m.FetchInt();
            string bg = m.FetchString();
            int id = B().AddMetaRoom(x, y, mw, mh, bg);
            w.MapEditor.Sync();
            return id;
        });
        vm.Int("ADDR", m =>
        {
            int meta = m.FetchInt(), xl = m.FetchInt(), xr = m.FetchInt(), ytl = m.FetchInt(), ytr = m.FetchInt(), ybl = m.FetchInt(), ybr = m.FetchInt();
            var b = B();
            if (!b.HasMeta(meta)) throw new CaosRunError(0x30, $"ADDR: no metaroom {meta}");
            int id = b.AddRoom(meta, xl, xr, ytl, ytr, ybl, ybr);
            w.MapEditor.Sync();
            return id;
        });
        // RATE @0046CCA0 (Map::SetCARates; run error 0x2b for a type outside 0..15 or a CA outside 0..19): gain, loss,
        // diffusion (+ its square root, which the engine stores beside it). The string r-value @0046CE20 is " gain loss
        // diffusion" (C++ stream floats; run error 0x4b).
        vm.Command("RATE", m =>
        {
            int type = m.FetchInt(), ca = m.FetchInt();
            float g = m.FetchFloat(), l = m.FetchFloat(), d = m.FetchFloat();
            if (type < 0 || type >= 16 || ca < 0 || ca >= 20) throw new CaosRunError(0x2b, $"RATE {type} {ca}");
            w.CaRates[type * 20 + ca] = (g, l, d, MathF.Sqrt(d));
        });
        vm.String("RATE", m =>
        {
            int type = m.FetchInt(), ca = m.FetchInt();
            var r = type >= 0 && type < 16 && ca >= 0 && ca < 20 ? w.CaRates[type * 20 + ca] : w.CaRates[0];
            string F(float v) => v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture);
            return $" {F(r.Gain)} {F(r.Loss)} {F(r.Diff)}";
        });
        // MMSC / RMSC @00470680 / @00470590 (command, string r-value @00470840 / @00470770): the music track of the metaroom /
        // room at a point (Map::SetMetaRoomTrack, SetRoomTrack; a point in no metaroom / room is run error 0x26). The
        // tracks only come back through the r-values (the sound engine is not modelled).
        vm.Command("MMSC", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt(); string t = m.FetchString();
            w.MapEditor.SyncIfDirty();
            if (!w.Map.MetaRoomIdAt(x, y, out int id) || id < 0) throw new CaosRunError(0x26, $"MMSC {x} {y}");
            w.MetaTrack[id] = t;
        });
        vm.Command("RMSC", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt(); string t = m.FetchString();
            w.MapEditor.SyncIfDirty();
            int id = w.Map.RoomIdAtMapId(x, y);
            if (id < 0) throw new CaosRunError(0x26, $"RMSC {x} {y}");
            w.RoomTrack[w.Rooms[id].MapId] = t;
        });
        vm.String("MMSC", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            if (!w.Map.MetaRoomIdAt(x, y, out int id) || id < 0) throw new CaosRunError(0x26, $"MMSC {x} {y}");
            return w.MetaTrack.GetValueOrDefault(id, "");
        });
        vm.String("RMSC", m =>
        {
            int x = m.FetchInt(), y = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            int id = w.Map.RoomIdAtMapId(x, y);
            if (id < 0) throw new CaosRunError(0x26, $"RMSC {x} {y}");
            return w.RoomTrack.GetValueOrDefault(w.Rooms[id].MapId, "");
        });
        // MAPW/MAPH @0046D320/@0046D350 (Map::GetMapDimensions @00516000: the float dimensions rounded); EMID @0046DE30 and
        // ERID @0046E050 (-1 = every room, else the metaroom's rooms, 0x4c if none): " id" per id (a leading space each) in the
        // map's list order; RLOC @0046E2A0 "xl xr ytl ytr ybl ybr" (0x4d) and MLOC @0046E520 "x y w h" (0x26), both rounded.
        vm.Int("MAPW", _ => (int)MathF.Round(w.MapEditor.Builder?.Width ?? (float)w.Map.Width));
        vm.Int("MAPH", _ => (int)MathF.Round(w.MapEditor.Builder?.Height ?? (float)w.Map.Height));
        vm.String("EMID", _ =>
        {
            w.MapEditor.SyncIfDirty();
            return string.Concat(w.Metarooms.Select(mr => " " + mr.Id));
        });
        vm.String("ERID", m =>
        {
            int meta = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            if (meta != -1 && !w.Metarooms.Any(mr => mr.Id == meta)) throw new CaosRunError(0x4c, $"ERID {meta}");
            return string.Concat(w.Rooms.Where(r => meta == -1 || r.Metaroom == meta).Select(r => " " + WorldMap.CaosRoomId(r)));
        });
        vm.String("RLOC", m =>
        {
            int id = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            var r = w.Map.RoomByCaosId(id) ?? throw new CaosRunError(0x4d, $"RLOC {id}");
            int R(double v) => (int)MathF.Round((float)v);
            return $"{R(r.X0)} {R(r.X1)} {R(r.Cl.Y)} {R(r.Cr.Y)} {R(r.Fl.Y)} {R(r.Fr.Y)}";
        });
        vm.String("MLOC", m =>
        {
            int id = m.FetchInt();
            w.MapEditor.SyncIfDirty();
            if (!w.Map.MetaRoomLocation(id, out int x, out int y, out int mw, out int mh)) throw new CaosRunError(0x26, $"MLOC {id}");
            return $"{x} {y} {mw} {mh}";
        });
        // DELR @0046C3F0 (0x23), DELM @0046C430 (0x24), ADDB @0046C470 (0x25), BKGD @0046C730 (0x27) / string @0046D640 (0x33),
        // BKDS @0046D710 (0x4e), DMAP @00461D50.
        vm.Command("DELR", m => { int id = m.FetchInt(); if (!w.MapEditor.RemoveRoom(id)) throw new CaosRunError(0x23, $"DELR {id}"); });
        vm.Command("DELM", m => { int id = m.FetchInt(); if (!w.MapEditor.RemoveMetaroom(id)) throw new CaosRunError(0x24, $"DELM {id}"); });
        vm.Command("ADDB", m =>
        {
            int id = m.FetchInt(); string name = m.FetchString();
            (w.MapEditor.BackgroundSet(id) ?? throw new CaosRunError(0x25, $"ADDB {id}")).Add(name);
        });
        vm.Command("BKGD", m =>
        {
            // the transition plays only on the main camera in the current metaroom (a remote one gets 0)
            int id = m.FetchInt(); string name = m.FetchString(); int transition = m.FetchInt();
            var set = w.MapEditor.BackgroundSet(id);
            if (Cam(m) is { } cam)
            {
                if (set != null && set.Contains(name)) cam.BgName = name;
                return;
            }
            if (set == null || !set.Contains(name)) throw new CaosRunError(0x27, $"BKGD {id} {name}");
            w.MetaroomBackground[id] = name;
            if (id == w.CurrentMetaroom && transition is 1 or 2) w.ScreenTransition = transition;
        });
        vm.String("BKGD", m =>
        {
            int id = m.FetchInt();
            if (w.MapEditor.BackgroundSet(id) == null) throw new CaosRunError(0x33, $"BKGD {id}");
            if (Cam(m) is { BgName: { } bn }) return bn;
            return w.MetaroomBackground.GetValueOrDefault(id, "");
        });
        vm.String("BKDS", m =>
        {
            int id = m.FetchInt();
            return string.Join(",", w.MapEditor.BackgroundSet(id) ?? throw new CaosRunError(0x4e, $"BKDS {id}"));
        });
        vm.Command("DMAP", m => w.MapImageEnabled = m.FetchInt() != 0);
        // LINK @0046CB90 → Map::SetLinkPermiability @0051A300 (run error 0x48 if false: perm outside 0..100, the
        // same room twice, an invalid room). See MapBuilder.SetLink.
        vm.Command("LINK", m =>
        {
            int r1 = m.FetchInt(), r2 = m.FetchInt(), perm = m.FetchInt();
            if (w.MapEditor.Builder is not { } mb || !mb.SetLink(r1, r2, perm))   // the builder owns links
                throw new CaosRunError(0x48, $"LINK {r1} {r2} {perm}");
            w.MapEditor.Dirty = true;
            w.MapEditor.Sync();                                    // the CA sees the link at once, as in DS (as DOOR)
        });
        // GRID r-value @0046DD10 → Map::SearchForAdjacentRoom: the room next to the agent's centre in direction 0-3
        // (left, right, up, down) else -1. An invalid agent is run error 9. In a vehicle (movement status 3) whose CABV is
        // >= 0 the answer is -1 outright.
        vm.Int("GRID", m =>
        {
            var ca = m.FetchAgent() ?? throw new CaosRunError(9, "GRID: invalid agent");
            int dir = m.FetchInt();
            var a = C2ECaos.A(ca);
            if (a.Carrier != 0 && w.Get(a.Carrier) is Agent v && v.Vehicle is Cabin cab && cab.Cabv >= 0) return -1;
            return w.Map.AdjacentRoom((float)a.CentreX, (float)a.CentreY, dir);
        });
        // LINK r-value @0046D2D0 → Map::GetLinkPermiability @0051A280: an invalid room = run error 0x49, else the
        // link's perm (Link +0xc) or 0 with no link (the same pairing test as the command above).
        vm.Int("LINK", m =>
        {
            int r1 = m.FetchInt(), r2 = m.FetchInt();
            if (w.MapEditor.Builder is not { } mb || !mb.Rooms.ContainsKey(r1) || !mb.Rooms.ContainsKey(r2))
                throw new CaosRunError(0x49, $"LINK {r1} {r2}");
            return mb.FindLink(r1, r2)?.Perm ?? 0;
        });
        // DOOR r-value @0046D280 → Map::GetDoorPermiability @00516A70 (GetDoorBetweenRooms @00518120: the first
        // two-room door in room r1's list joining r1 and r2): the door's perm, run error 0x2e with no door or an invalid room.
        vm.Int("DOOR", m =>
        {
            int r1 = m.FetchInt(), r2 = m.FetchInt();
            if (w.Map.ByMapId.TryGetValue(r1, out var pa))
                foreach (var d in pa.Doors)
                    if ((d.RoomA == r1 && d.RoomB == r2) || (d.RoomA == r2 && d.RoomB == r1)) return d.Perm;
            throw new CaosRunError(0x2e, $"DOOR {r1} {r2}");
        });
        // TIME @00466770: World::GetTimeOfDay(true, 0), the day part of the current tick (HIST TIME's function).
        vm.Int("TIME", _ => w.Calendar.TimeOfDay((uint)w.Tick));
        // DOOR r1 r2 perm (DS CAOS): sets the permeability of the door lines
        // between two rooms, which falls, feet and sight read (Door.Perm), then both rooms' CA weights are
        // recalculated (Map::SetDoorPermiability @00516A10). Its run error is taken as LINK's 0x48. No door between
        // the rooms: a run error.
        vm.Command("DOOR", m =>
        {
            int r1 = m.FetchInt(), r2 = m.FetchInt(), perm = m.FetchInt();
            // the builder's doors are the truth
            if (w.MapEditor.Builder is not { } mb || perm < 0 || perm > 100 || r1 == r2 || !mb.Rooms.ContainsKey(r1) || !mb.Rooms.ContainsKey(r2))
                throw new CaosRunError(0x48, $"DOOR {r1} {r2} {perm}");
            if (mb.SetDoorPerm(r1, r2, perm) == 0) throw new CaosRunError(0x48, $"DOOR {r1} {r2}: no door between the rooms");
            w.MapEditor.Sync();
        });
        // CACL @0046D0F0 → AgentManager::UpdateSmellClassifierList @004A1470: smell CA → the classifier's
        // category (SmellClassifier.SetCategory).
        vm.Command("CACL", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt(), ca = m.FetchInt();
            if (f == 0 && g == 0 && s == 0 || !w.Smells.SetCategory(ca, C2EWorld.CategoryFor(f, g)))
                throw new CaosRunError(0x6F, $"CACL {f} {g} {s} {ca}");
        });
    }

    // Map building: MAPK @0046C3D0 = Map::Reset, MAPD @0046CAF0 = SetMapDimensions (silently ignored if
    // too small), BRMI @0046DC80 = SetIndexBases (ignored if out of range), ADDM @0046D380 = AddMetaRoom (the new
    // metaroom's id), ADDR @0046D490 = AddRoom (the new room's id, run error 0x30 on failure). They edit w.MapEditor.Builder; the
    // world's CA rooms and WorldMap are rebuilt after each (w.MapEditor.Sync()).
    MapBuilder B() => w.MapEditor.Builder ?? throw new CaosRunError(CaosRunError.Unsupported, "map commands need MAPK first (no builder on a loaded map)");
}
