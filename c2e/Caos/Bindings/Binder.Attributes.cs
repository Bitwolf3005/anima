using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    // @00461440: World::SetTintManager(index, 5 bytes); the table is only read back by TNTW (not saved here)
    readonly Dictionary<int, short[]> worldTints = new();

    void RegisterAttributes()
    {
        // STPT @00457550: TARG's vtable +0x24 (+4 subobject) = Agent::StopAllScripts @0048B910 (no LOCK test)
        vm.Command("STPT", m =>
            ((ScriptedAgent)(m.Target ?? throw new CaosRunError(CaosRunError.InvalidTarg, "STPT of an invalid agent"))).Scripts.StopAll());

        // --- attributes
        // ATTR @00454EB0 → Agent::SetAttributes @00493600: stores +0xB64; with ATTR 64 and a valid position (+0xC4C),
        // TestCurrentLocation(forced) (vtable +0x4C: Agent @00490220 = TestMoveTo at its position, SkeletalCreature
        // @00428D60 = TestMoveBy(0, 0)); a failure returns at once (the new ATTR stays) and ATTR throws 0x18 with the
        // position. Then status 0 → 2 with ATTR 32, 2 → 0 without (carried: unchanged); ATTR 128 clears +0xC10.
        w.Placement.TestCurrentLocation =a => TestMoveTo(a, (float)a.X, (float)a.Y, false);   // Agent @00490220 (non-creatures only)
        vm.Command("ATTR", m =>
        {
            var a = T(m);
            a.Attr = m.FetchInt();
            if ((a.Attr & 64) != 0 && !a.InvalidPosition
                && !(a.Kind == Kind.Creature ? TestMoveBy(a, 0f, 0f, true) : TestMoveTo(a, (float)a.X, (float)a.Y, true)))
                throw new CaosRunError(0x18, $"Invalid map position ({(float)a.X}, {(float)a.Y})", (float)a.X, (float)a.Y);
            int st = w.GetMovementStatus(a.Id);
            if ((a.Attr & 32) != 0 ? st == 0 : st == 2) w.Floaters.Set(a, (a.Attr & 32) != 0);
            if ((a.Attr & 128) != 0) a.Moving = true;
        });
        vm.Command("CLAC", m => { var s = S(m); s.A.Clac = m.FetchInt(); s.A.ClickState = -1; });   // @00454D30, @004944C0
        vm.Int("CLAC", m => { var s = S(m); return s.A.ClickState == -1 ? s.A.Clac : -2; });         // @00454AD0
        vm.Command("CLIK", m =>                                  // @00454DD0: -1 -1 -1 is CLAC -1
        {
            var s = S(m);
            int x = m.FetchInt(), y = m.FetchInt(), z = m.FetchInt();
            if (x == -1 && y == -1 && z == -1) { s.A.Clac = -1; s.A.ClickState = -1; }
            else { (s.A.ClickCycle[0], s.A.ClickCycle[1], s.A.ClickCycle[2]) = (x, y, z); s.A.ClickState = 0; }
        });
        vm.Int("CLIK", m =>                                      // @00454B60: 0 = position + 1, 1..3 = the messages
        {
            int n = m.FetchInt();
            var s = S(m);
            if (n < 0 || n > 3) throw new CaosRunError(0x59, "CLIK index out of range");
            if (s.A.ClickState == -1 && s.A.Clac != -2) return -2;
            if (n == 0) return (s.A.ClickState == -1 ? -2 : s.A.ClickState) + 1;
            return s.A.ClickState == -1 ? -2 : s.A.ClickCycle[n - 1];
        });
        // CATO @0045D7F0 → Agent::SetOverrideCategory (+cb0); GetCategoryIdOfAgent takes it if >= 0, else the
        // classifier's category. The terrarium keeps one Category per agent.
        vm.Command("CATO", m => { int c = m.FetchInt(); var a = T(m); a.Category = c >= 0 ? c : C2EWorld.CategoryFor(a.Family, a.Genus); });
        // CATA @0045D870: TARG's GetCategoryIdOfAgent (invalid TARG = error 7). CATI @0045D5E0: a Classifier(f, g, s, 0)
        // through GetCategoryIdOfClassifier (byte family/genus, as Classifier stores them). CATX @0045D650: the name.
        vm.Int("CATA", m => w.GetCategoryIdOfAgent(T(m).Id));
        vm.Int("CATI", m => { int f = m.FetchInt(), g = m.FetchInt(); m.FetchInt(); return C2EWorld.CategoryFor((byte)f, (byte)g); });
        vm.String("CATX", m => w.GetCategoryName(m.FetchInt()));
        vm.Command("IMSK", m => { var a = T(m); a.Imsk = m.FetchInt(); });   // @00455060: input event mask (+a98); no input events here
        vm.Int("IMSK", m => T(m).Imsk);                                       // @00454220
        // the input r-values: KEYD @00464770 (IsKeyDown), MOPX/MOPY @004647A0/@004647E0 (App+0xCC/+0xD0
        // through ScreenToWorld: our mouse is kept in world coordinates, approx when the camera moved since), MOVX/MOVY
        // @00464820/@00464840 (InputManager::GetMouseVX/VY)
        vm.Int("KEYD", m => w.Input.KeysDown.Contains(m.FetchInt()) ? 1 : 0);
        vm.Int("MOPX", _ => (int)Math.Floor(w.Pointer.Mouse.x));
        vm.Int("MOPY", _ => (int)Math.Floor(w.Pointer.Mouse.y));
        vm.Float("MOVX", _ => w.Input.MouseVX);
        vm.Float("MOVY", _ => w.Input.MouseVY);
        // HOTS @00456B10: the pointer's IsTouching(0, 0), the agent at its hotspot (NULL without a pointer)
        vm.Agent("HOTS", _ => w.Get(C2EWorld.HandId) is { } hand && w.Hits.IsTouching(hand, 0, 0) is { } t ? h.Of(t.Id) : null);
        // HOTP @00456BC0: -1 without a pointer or with nothing at its hotspot (IsTouching(0, 0)), 0 over a non-compound
        // agent, else the compound agent's GetPartOver (vtable +0x144) at the hotspot
        vm.Int("HOTP", _ => w.Get(C2EWorld.HandId) is not { } hand || w.Hits.IsTouching(hand, 0, 0) is not { } t ? -1
            : t.Scripted && t.Script != null && !t.Simple ? w.Hits.GetPartOver(t, w.Pointer.Hotspot.x, w.Pointer.Hotspot.y) : 0);
        // TRAN @00461CB0: the virtual SetPixelPerfectTesting(t != 0, part): a simple agent's own flag (part ignored), a
        // compound agent's part flag when the part exists (else nothing); read by HitTest (HOTS, the hand)
        vm.Command("TRAN", m =>
        {
            T(m); bool on = m.FetchInt() != 0; int part = m.FetchInt();
            var sa = S(m);
            if (sa.A.Simple) sa.A.PixelPerfect = on;
            else if (sa.A.Parts.TryGetValue(part, out var p)) p.PixelPerfect = on;
        });
        // TRAN r-value @004588C0: 1 when TARG's HitTest (vtable +0x6C) at the world point (x, y), pixel test on, misses
        vm.Int("TRAN", m => { var a = T(m); int x = m.FetchInt(), y = m.FetchInt(); return w.Hits.HitTest(a, (float)x, (float)y, true) ? 0 : 1; });
        // TYPE @00457400: agents by class: invalid -1, creature 7, vehicle 6, compound 5, pointer 4, simple 3
        vm.Int("TYPE", m => m.FetchGeneric() switch
        {
            { Type: CaosType.Int } => 0, { Type: CaosType.Float } => 1, { Type: CaosType.String } => 2,
            var v when v.Agent == null => -1,
            var v => C2ECaos.A(v.Agent!) is var a && a.Kind == Kind.Creature ? 7
                : a.Vehicle != null ? 6 : a.Id == C2EWorld.HandId ? 4 : a.Script != null && !a.Simple ? 5 : 3,
        });
        vm.Command("WTNT", m =>
        {
            int idx = m.FetchInt();
            var t = new short[5];
            for (int k = 0; k < 5; k++) t[k] = (byte)m.FetchInt();
            worldTints[idx] = t;
        });
        // TNTW @004614B0: index, invalid TARG = error 7, then Tint(world tint manager idx's table, part, false): TINT with that
        // table (a manager never set is all 128, its constructor @0048A8A0)
        vm.Command("TNTW", m =>
        {
            int idx = m.FetchInt();
            var t = T(m);
            if (t.Kind == Kind.Creature || S(m) is not { } sa) return;
            if (sa.A.Simple ? sa.A.Parts.ContainsKey(0) : m.Part >= 0 && sa.A.Parts.ContainsKey(m.Part))
            {
                var p = P(m);
                if (Bitmaps(p) is var n && n != int.MaxValue) p.Retint(n, false, worldTints.TryGetValue(idx, out var tb) ? tb : ImagePart.NeutralTint);
            }
        });
        // UCLN @00458970: invalid TARG = error 7, then UnClone (vtable +0x88): SimpleAgent @004B4730 / CompoundAgent @004A63E0
        // (the PART's CompoundPart::UnClone @004A7090) swap a cloned image for a fresh plain one of the same file
        vm.Command("UCLN", m =>
        {
            var t = T(m);
            if (t.Kind == Kind.Creature || S(m) is not { } sa) return;
            if (sa.A.Simple ? sa.A.Parts.ContainsKey(0) : m.Part >= 0 && sa.A.Parts.ContainsKey(m.Part))
            {
                var p = P(m);
                if (p.Tint != null && Bitmaps(p) is var n && n != int.MaxValue) p.UnClone(n, !sa.A.Simple);
            }
        });
        // DisplayHandlers::Command_LINE @004617A0: x1 y1 x2 y2 r g b on off, then TARG (invalid = error 7). Both ends equal
        // = ResetLines, else EntityImage::DrawLine on the creature's image, a simple agent's or a compound's part 0 (not PART)
        vm.Command("LINE", m =>
        {
            var v = new int[9];
            for (int k = 0; k < 9; k++) v[k] = m.FetchInt();
            var t = T(m);
            if (S(m) == null) return;
            if (v[0] == v[2] && v[1] == v[3]) w.Lines.ResetLines(t);
            else w.Lines.DrawLine(t, v[0], v[1], v[2], v[3], (byte)v[4], (byte)v[5], (byte)v[6], (byte)v[7], (byte)v[8]);
        });
        // CreatureHandlers::Command_DSEE @0045B0C0: App+9A = (n != 0)
        vm.Command("DSEE", m => w.ShowAttention = m.FetchInt() != 0);
        // VISI @00457370: TARG's vtable +0x60, on the main camera's view (C2EWorld.Visible)
        vm.Int("VISI", m => { var a = T(m); m.FetchInt(); return w.Visible(a) ? 1 : 0; });
        // TOUC @004547A0 → Agent::CanTouch @00491BD0: 0 if either is NULL or both the same agent (+2a4 is the
        // agent's own handle), else the boxes (+bcc/+bd0 and +c60/+c64, floats) overlap, edges included.
        vm.Int("TOUC", m =>
        {
            var p = m.FetchAgent();
            var q = m.FetchAgent();
            if (p == null || q == null) return 0;
            var (a, b) = (C2ECaos.A(p), C2ECaos.A(q));
            if (a.Id == b.Id) return 0;
            float ax = (float)a.X, ay = (float)a.Y, bx = (float)b.X, by = (float)b.Y;
            return ax <= (float)b.W + bx && bx <= (float)a.W + ax && ay <= (float)b.H + by && by <= (float)a.H + ay ? 1 : 0;
        });
    }
}
