using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterMovement()
    {
        vm.Command("CORE", m =>
        {
            var a = T(m);
            float f0 = m.FetchFloat(), f1 = m.FetchFloat(), f2 = m.FetchFloat(), f3 = m.FetchFloat();
            var (b0, b1, b2, b3) = CoreBox(f0, f1, f2, f3);
            a.SetCoreBox(b0, b1, b2, b3);
        });
        vm.Int("TCOR", m =>
        {
            var a = T(m);
            float f0 = m.FetchFloat(), f1 = m.FetchFloat(), f2 = m.FetchFloat(), f3 = m.FetchFloat();
            var old = (a.CoreA, a.CoreB, a.CoreC, a.CoreD);
            var (b0, b1, b2, b3) = CoreBox(f0, f1, f2, f3);
            a.SetCoreBox(b0, b1, b2, b3);
            bool ok = a.Kind == Kind.Creature ? TestMoveBy(a, 0f, 0f, true) : TestMoveTo(a, (float)a.X, (float)a.Y, true);
            a.SetCoreBox(old.CoreA, old.CoreB, old.CoreC, old.CoreD);
            return ok ? 1 : 0;
        });
        vm.Command("DCOR", m => { var a = T(m); a.ShowCore = m.FetchInt() != 0; });
        // MTHX / MTHY @0045B960 / @0045B990: the creature's mouth map position (vtable +0x164, SkeletalCreature @00428BD0 =
        // the head's GetMouthMapPosition)
        vm.Float("MTHX", m => { CT(m); return w.Bodies.TryGetValue(T(m).Id, out var b) && b.Skel is { } s ? s.MouthX : 0f; });
        vm.Float("MTHY", m => { CT(m); return w.Bodies.TryGetValue(T(m).Id, out var b) && b.Skel is { } s ? s.MouthY : 0f; });
        vm.Command("VELO", m =>                          // on TARG: velocity, and it moves again
        {
            var a = T(m);
            (a.Vx, a.Vy) = (PhysicsCore.F(m.FetchFloat()), PhysicsCore.F(m.FetchFloat()));
            a.Moving = true;
        });
        vm.Variable("VELX", m => Vel(m, false));
        vm.Variable("VELY", m => Vel(m, true));
        vm.Command("MVTO", m => MoveAndFloat(m, false));
        vm.Command("FREL", m => { var a = m.FetchAgent(); S(m).A.FloatWith = a == null ? 0 : C2ECaos.A(a).Id; });
        vm.Command("FLTO", m => MoveAndFloat(m, true));
        // MVSF @00452440: GetMovementStatus (+0xB6C) not 0 (carried, in a vehicle, floating) is run error 0x71; then
        // the virtual MoveToSafePlace, false is run error 0x72; then MarkValidPositionNow @004937D0. A creature:
        // Skeleton.MoveToSafePlace (@00428A20, Map::FindSafeCreatureLocation's 5 px search); without a skeleton or DS
        // map the old stand-in (not decoded for that case), the body's bottom on the floor under its centre. Other
        // agents: Agent::MoveToSafePlace @0048CE00 = Map::FindSafeAgentLocation from the core position with the core
        // size (+0xC68/+0xC6C) and PERM, then MoveCoreTo @00490160 → the virtual MoveTo. The core box (+0xC70..+0xC7C)
        // is set by CORE (Agent::SetAlteredBoundingBox @0048B1D0); without one core = X, Y, W, H.
        vm.Command("MVSF", m =>
        {
            var a = T(m);                                            // invalid TARG (error 7) is checked before the fetches
            float x = m.FetchFloat(), y = m.FetchFloat();
            if (w.GetMovementStatus(a.Id) != 0) throw new CaosRunError(0x71, "MVSF only works on autonomous agents");
            if (a.Kind != Kind.Creature)
            {
                var (kx, ky, kw, kh) = a.CoreRect(x, y);
                if (!w.Map.FindSafeAgentLocation(kx, ky, kw, kh, a.Perm, out float sx, out float sy))
                    throw new CaosRunError(0x72, $"MVSF: no safe place near ({x}, {y})", x, y);
                Move(a, sx - a.CoreB, sy - a.CoreA);                 // MoveCoreTo: the result minus the core offsets
                return;
            }
            if (w.Bodies.TryGetValue(a.Id, out var b) && b.Skel is { } s)
            {
                if (!s.MoveToSafePlace(w.Map, a.Perm, x, y))
                    throw new CaosRunError(0x72, $"MVSF: no safe place near ({x}, {y})", x, y);
                double dx = s.Left - a.X, dy = s.Top - a.Y;
                (a.X, a.Y, a.W, a.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
                C2EWorld.MarkValidPositionNow(a);
                w.Placement.ShiftPassengers(a, dx, dy);
                a.Moving = true;                                     // MoveToSafePlace: +0xC10 = 0, it falls
                return;
            }
            Move(a, x, y);
            Move(a, a.X,w.Map.FloorUnder(a.CentreX, a.Y) - a.H);
        });
        // TMVT @00453CB0: a skeletal creature is run error 0x57; else TestMoveTo(x, y, forced) (vtable +0x44).
        vm.Int("TMVT", m =>
        {
            var a = T(m);
            if (a.Kind == Kind.Creature) throw new CaosRunError(0x57, "Operation not allowed on Creature");
            float x = m.FetchFloat(), y = m.FetchFloat();
            return TestMoveTo(a, x, y, true) ? 1 : 0;
        });
        vm.Command("MVBY", m =>
        {
            var a = T(m);
            float dx = m.FetchFloat(), dy = m.FetchFloat();
            if (!TestMoveByAny(a, dx, dy, false))
                throw new CaosRunError(w.GetMovementStatus(a.Id) == 3 ? 0x19 : 0x18,
                                       $"Invalid map position ({dx + (float)a.X}, {dy + (float)a.Y})",
                                       dx + (float)a.X, dy + (float)a.Y);
            w.Placement.MoveBy(a, dx, dy);
        });
        vm.Int("TMVB", m =>
        {
            var a = T(m);
            float dx = m.FetchFloat(), dy = m.FetchFloat();
            return TestMoveByAny(a, dx, dy, true) ? 1 : 0;
        });
        vm.Int("TMVF", m => { float x = m.FetchFloat(), y = m.FetchFloat(); return TestFoot(Cr(m), x, y, true) ? 1 : 0; });
        vm.Command("MVFT", m =>
        {
            float x = m.FetchFloat(), y = m.FetchFloat();
            var a = Cr(m);
            // Command_MVFT @0045B9E0: nothing while holding hands with the pointer (vtable +0x190 = +0x1398); a failed
            // TestMoveFootTo is run error 0x19 in a vehicle (movement status 3), else 0x18.
            if (w.Bodies.TryGetValue(a.Id, out var hh) && hh.HoldingHands) return;
            if (!TestFoot(a, x, y, false))
                throw new CaosRunError(w.GetMovementStatus(a.Id) == 3 ? 0x19 : 0x18, $"Invalid map position ({x}, {y})", x, y);
            if (w.Bodies.TryGetValue(a.Id, out var b) && b.Skel is { } s)
            {
                s.MoveFootTo(x, y);
                a.Moving = true;                                     // MoveFootTo: +0xC10 = 0, it falls
                double dx = s.Left - a.X, dy = s.Top - a.Y;
                (a.X, a.Y, a.W, a.H) = (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top);
                C2EWorld.MarkValidPositionNow(a);
                w.Placement.ShiftPassengers(a, dx, dy);
            }
            else Move(a, x - a.W / 2, y - a.H);
        });
        Num("POSL", m => (float)T(m).X);
        Num("POST", m => (float)T(m).Y);
        Num("POSR", m => (float)(T(m).X + T(m).W));
        Num("POSB", m => (float)(T(m).Y + T(m).H));
        Num("POSX", m => (float)T(m).CentreX);
        Num("POSY", m => (float)T(m).CentreY);

        // --- pick-up points (AgentHandlers PUPT @004563A0, PUHL @00456450: pose x y on TARG; the r-values
        // @00456740/@00456800 take pose and 1 = x, else y)
        // @00456740/@00456800 take pose and 1 = x, else y). Setting a pose outside the vector: run error 0x41. The
        // r-values are the carry's own virtuals (GetMapCoordOfWhereIPickUpAgentsFrom relative, GetMyOffsetOf…), __ftol.
        vm.Command("PUPT", m => { int p = m.FetchInt(), x = m.FetchInt(), y = m.FetchInt(); var s = S(m);
            if (s.A.Id == C2EWorld.HandId) s.A.HandPoses = h.Files.Sprite("hand").Length;
            if (!s.A.SetPoint(s.A.PickupPoints, p, x, y)) throw new CaosRunError(0x41, "Invalid pose for PUPT/PUHL"); });
        vm.Command("PUHL", m => { int p = m.FetchInt(), x = m.FetchInt(), y = m.FetchInt(); var s = S(m);
            if (s.A.Id == C2EWorld.HandId) s.A.HandPoses = h.Files.Sprite("hand").Length;
            if (!s.A.SetPoint(s.A.HandlePoints, p, x, y)) throw new CaosRunError(0x41, "Invalid pose for PUPT/PUHL"); });
        vm.Int("PUPT", m => { int p = m.FetchInt(), xy = m.FetchInt(); var q = w.Carrying.PickUpPoint(T(m), p, true); return (int)(xy == 1 ? q.x : q.y); });
        vm.Int("PUHL", m => { int p = m.FetchInt(), xy = m.FetchInt(); var q = w.Carrying.PickedUpOffset(T(m), p); return (int)(xy == 1 ? q.x : q.y); });

        // RTAR @00456130: TARG = a random one of FindByFGS (MSVCRT rand() % count, not RandQD1), NULL if none
        vm.Command("RTAR", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var list = h.FindByFgs(f, g, s).ToList();
            m.Targ = list.Count == 0 ? null : list[w.CrtRand() % list.Count];
        });
        // STAR @00455E30: invalid OWNR = ThrowInvalidAgentHandle(8); FindBySightAndFGS @004A1890 from OWNR (as ESEE),
        // TARG = rand() % count steps into it, NULL if none
        vm.Command("STAR", m =>
        {
            var me = (ScriptedAgent)(m.Owner ?? throw new CaosRunError(8, "STAR without OWNR"));
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
            var list = h.FindByFgs(f, g, s).Where(o => w.Senses.CanSee(me.A.Id, C2ECaos.A(o).Id, me.A.Range)).ToList();
            m.Targ = list.Count == 0 ? null : list[w.CrtRand() % list.Count];
        });
        vm.Agent("PNTR", _ => h.Of(C2EWorld.HandId));
        // UNID @004546F0: the hand reads as the loaded save's pointer (DS's pointer is an agent with its own UNID)
        vm.Int("UNID", m => T(m).Id == C2EWorld.HandId ? w.PointerUnid : (int)T(m).Id);
        // MAME: OWNR's NAME variables
        vm.Variable("MAME", m =>
        {
            string n = ScriptedAgent.NameKey(m.FetchGeneric());
            var names = ((ScriptedAgent)(m.Owner ?? throw new CaosRunError(CaosRunError.InvalidAgentHandle, "MAME without OWNR"))).Names;
            if (!names.TryGetValue(n, out var v)) names[n] = v = new CaosVar();
            return v;
        });
    }

    // --- position. Not modelled: TMVT's wall test (the room test only).
    // The virtual MoveTo: Agent::MoveTo @00490110 sets the position (+0xBCC/+0xBD0) and the core position; SimpleAgent
    // @004B4490 and CompoundAgent @004A55C0 add the entity images (presentation); Vehicle @004BC200 shifts its
    // passengers when it moved. None writes +0xC10: a resting agent stays at rest where it is put until VELO,
    // ACCG, ATTR or a carry clears +0xC10 (Agent::HandleMovementWhenAutonomous @00490460 skips it while set).
    void Move(Agent a, double x, double y)
    {
        double dx = x - a.X, dy = y - a.Y;
        (a.X, a.Y) = (x, y);
        C2EWorld.MarkValidPositionNow(a);        // MVTO, FLTO (MoveAndFloatHelper), MVSF, MVFT
        // a creature: its skeleton moves with it, else the next walk step puts it back
        if (a.Kind == Kind.Creature && w.Bodies.TryGetValue(a.Id, out var cb) && cb.Skel is { } sk) sk.MoveBy((float)dx, (float)dy);
        w.Placement.ShiftPassengers(a, dx, dy);                // Vehicle::MoveTo @004BC200
        // the velocity stays: SimpleAgent::MoveTo @004B4490 → Agent::MoveTo @00490110 and MVSF's
        // MoveToSafePlace / MarkValidPositionNow never write it (+bbc)
        // a creature: MVTO/FLTO refuse it (0x57); only the no-skeleton MVSF/MVFT stand-ins come here.
    }
    // Agent::TestMoveTo @00490290 (virtual +0x44): unforced, only agents that suffer collisions (ATTR 64) are
    // tested; floating (2) or carried (4) pass; in a vehicle (3) the diamond must be inside the cabin (CABN plus the
    // vehicle's position); else Map::IsAgentLocationValidInRoomSystem at the core position with the core size and
    // PERM (+0xC08). SkeletalCreature::TestMoveTo @00428D20 is never reached from MVTO (0x57 first).
    bool TestMoveTo(Agent a, float x, float y, bool force)
    {
        if (!force && (a.Attr & 64) == 0) return true;
        int st = w.GetMovementStatus(a.Id);
        if (st is 2 or 4) return true;
        if (st == 3 && w.Get(a.Carrier) is { Vehicle: Cabin c } v)
        {
            float vx = (float)v.X, vy = (float)v.Y;
            var (kx, ky, kw, kh) = a.CoreRect(x, y);
            return WorldMap.IsAgentLocationValidInRectangle(kx, ky, kw, kh, c.Left + vx, c.Right + vx, c.Top + vy, c.Bottom + vy);
        }
        var (cx, cy, cw, ch) = a.CoreRect(x, y);
        return w.Map.IsAgentLocationValid(cx, cy, cw, ch, a.Perm);
    }
    // CORE @0044FC10 / TCOR @0044FB10 / DCOR @0044FA80: invalid TARG is error 7 first. The four floats are a0 a1 a2 a3; the Box
    // is (min(a0,a1), min(a2,a3), max(a2,a3), max(a0,a1)). TCOR sets the box, runs TestCurrentLocation(true) (TestMoveTo at its
    // position, forced) and puts the old box back.
    static (float, float, float, float) CoreBox(float a0, float a1, float a2, float a3) =>
        (Math.Min(a0, a1), Math.Min(a2, a3), Math.Max(a2, a3), Math.Max(a0, a1));
    // MVTO @00452520 / FLTO @00452540 → MoveAndFloatHelper @00452560: TARG invalid is error 7; FLTO adds
    // FloatRelativeToWorld of (0, 0) (the FREL agent's position, else the main camera's view position) to the
    // fetched x, y (float adds). Floating (status 2): FloatTo @004937A0 (the float position = WorldToFloatRelative
    // of x, y; CameraPositionNotify moves it there) and MarkValidPositionNow, no test. A skeletal creature is run
    // error 0x57 ("Operation not allowed on Creature"). Then TestMoveTo unforced; false is 0x19 in a vehicle, else
    // 0x18 ("Invalid map position"); then the virtual MoveTo and MarkValidPositionNow.
    void MoveAndFloat(CaosMachine m, bool flto)
    {
        var a = T(m);
        float x, y;
        if (flto)
        {
            var o = w.Floaters.Origin(a);
            x = m.FetchFloat() + o.X; y = m.FetchFloat() + o.Y;
        }
        else { x = m.FetchFloat(); y = m.FetchFloat(); }
        if (w.GetMovementStatus(a.Id) == 2)
        {
            (a.FloatX, a.FloatY) = w.Floaters.WorldToFloatRelative(a, x, y);
            w.Floaters.CameraPositionNotify(a);
            C2EWorld.MarkValidPositionNow(a);
            return;
        }
        if (a.Kind == Kind.Creature) throw new CaosRunError(0x57, "Operation not allowed on Creature");
        if (!TestMoveTo(a, x, y, false))
            throw new CaosRunError(w.GetMovementStatus(a.Id) == 3 ? 0x19 : 0x18, $"Invalid map position ({x}, {y})", x, y);
        Move(a, x, y);
        // PointerAgent::MoveTo @004AD6B0 warps the OS mouse to the pointer (__ftol: truncated to whole pixels), so its
        // next Update's MoveTo(mouse) puts it at the truncated position
        if (a.Id == C2EWorld.HandId) (w.Pointer.MouseX, w.Pointer.MouseY) = ((int)x, (int)y);
    }
    // VELX @00453A10 / VELY @00453A90: the agent's VelocityVariable (+0xB80, TARG; error 7 if invalid). Its type
    // (+8) is 0 from the ctor and its Get/Set @0051CCD0/@0051CE40 never change it, so it always reads as an
    // integer: the float velocity rounded (FISTP, to even); OUTV prints "3", not "3.000000" (checked live
    // against DS with the sneeze script). A write stores the float and clears +0xC10, so the agent moves again, as VELO does.
    CaosVar Vel(CaosMachine m, bool y)
    {
        var a = T(m);
        var v = CaosVar.Of((int)Math.Round((float)(y ? a.Vy : a.Vx), MidpointRounding.ToEven));
        v.Written = x => { var f = PhysicsCore.F(x.AsFloat); if (y) a.Vy = f; else a.Vx = f; a.Moving = true; };
        return v;
    }
    // MVBY @00452700 / TMVB @00453D90: TARG invalid is error 7; the virtual TestMoveBy(dx, dy, force) (vtable +0x48),
    // unforced for MVBY, forced for TMVB. Agent::TestMoveBy @004903E0 = TestMoveTo(x + dx, y + dy) (float adds, disasm);
    // SkeletalCreature::TestMoveBy @00428DD0 (no 0x57 for a creature here). MVBY: false is run error 0x19 in a
    // vehicle, else 0x18, at the position + (dx, dy); then the virtual MoveBy (vtable +0x38), no MarkValidPositionNow.
    bool TestMoveByAny(Agent a, float dx, float dy, bool force) => a.Kind == Kind.Creature
        ? TestMoveBy(a, dx, dy, force)
        : TestMoveTo(a, dx + (float)a.X, dy + (float)a.Y, force);
    // TMVF @00453E30 / MVFT @0045B9E0 (creature TARG): SkeletalCreature::TestMoveFootTo @00428CE0 = TestMoveBy
    // @00428DD0 of (x, y) − the down foot; MoveFootTo @00428C40. TestMoveBy: carried or floating → 1; in a
    // vehicle the cabin-rectangle test; else the room-system test of the moved feet and top.
    // MVFT tests unforced (only agents that suffer collisions, attr 64), a failure is run error 24/25; while
    // holding hands with the pointer MVFT does nothing. No skeleton: TMVT's room test.
    bool TestFoot(Agent a, float x, float y, bool force)
    {
        if (!force && (a.Attr & 64) == 0) return true;
        if (!w.Bodies.TryGetValue(a.Id, out var b) || b.Skel is not { } s)
            return a.Carrier != 0 || w.Map.RoomAt(x, y) != null;
        return TestMoveBy(a, x - s.DownX, y - s.DownY, force);
    }
    // SkeletalCreature::TestMoveBy @00428DD0 (vtable +0x48). No skeleton (no body data): passes.
    bool TestMoveBy(Agent a, float dx, float dy, bool force)
    {
        if (!force && (a.Attr & 64) == 0) return true;
        int st = w.GetMovementStatus(a.Id);
        if (st is 2 or 4) return true;
        if (!w.Bodies.TryGetValue(a.Id, out var b) || b.Skel is not { } s) return true;
        if (st == 3)
        {
            // Map::IsCreatureLocationValidInRectangle @00510220: GetCreaturePoints @005100F0's four points (each
            // foot, and each foot's x at the top's y) through ArePointsInRectangle @0050FD50, the cabin as in
            // Agent::TestMoveTo (disasm @00428E68: CABN + the vehicle's position, the same field order).
            if (w.Get(a.Carrier) is not { Vehicle: Cabin c } v) return true;
            float vx = (float)v.X, vy = (float)v.Y, l = c.Left + vx, r = c.Right + vx, t = c.Top + vy, bt = c.Bottom + vy;
            float lx = dx + s.Points[1].x, ly = dy + s.Points[1].y, rx = dx + s.Points[2].x, ry = dy + s.Points[2].y,
                  top = dy + s.Top;
            bool Out(float px, float py) => px <= l || r <= px || py <= t || bt <= py;
            return !(Out(lx, ly) || Out(rx, ry) || Out(lx, top) || Out(rx, top));
        }
        return w.Map.IsCreatureLocationValid(dx + s.Points[1].x, dy + s.Points[1].y, dx + s.Points[2].x, dy + s.Points[2].y,
                                             dy + s.Top, a.Perm);
    }
    Agent Cr(CaosMachine m) => T(m).Kind == Kind.Creature ? T(m) : throw new CaosRunError(0x3E, "TARG is not a creature");   // GetCreatureTarg @004C7420
}
