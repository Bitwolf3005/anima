using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterCreatureScripts()
    {
        // APPR @0045BB30: Approach(1) (vtable +0x1A4) true = still going: block; re-dispatched each tick until done.
        // Our Approach returns true when done.
        vm.Command("APPR", m =>
        {
            var c = CT(m);
            bool going = !w.Actions.Approach(c, BT(m));
            if (!going) { if (m.IsBlocked) m.UnBlock(); }
            else if (!m.IsBlocked) m.Block();
        });
        // TOUC @0045BE80: first call blocks and reaches out (ReachOut(0), vtable +0x158); nonzero (can't reach, holds it,
        // already there) unblocks at once; else it stays blocked until the reach pose is reached (vtable +0x184)
        vm.Command("TOUC", m =>
        {
            var c = CT(m); var b = BT(m);
            if (!m.IsBlocked)
            {
                m.Block();
                if (w.Actions.ReachOut(c, b) != 0) { m.UnBlock(); return; }
            }
            if (b.Skel is not Skeleton s || s.Reached()) m.UnBlock();
        });
        // DRIV r-value @0045CE60: the drive's level (DriveFaculty +0x10)
        vm.Float("DRIV", m =>
        {
            var c = CT(m);
            int d = m.FetchInt();
            // FloatRV_DRIV @0045CE60: no index check; Creature::GetDriveLevel @004190F0 gives -1.0 outside 0..19
            // (disasm: FLD of the -1.0 constant), and a level <= -1 is run error 0x53 ("No such drive number")
            double v = (float)c.GetDriveLevel(d);
            if (v <= -1.0) throw new CaosRunError(0x53, "No such drive number");
            return (float)v;
        });
        // HELD @00455D10: what TARG carries (Agent vtable +0x6C), null if nothing
        vm.Agent("HELD", m => w.Carrying.GetCarried(T(m)) is Agent a ? h.Of(a) : null);   // AgentRV_HELD @00455D10: GetCarried
        // DROP @004586F0: TARG invalid is error 7; what TARG carries (vtable +0x6C) gets TryToBeDropped(TARG, 0, 0, forced)
        // at once. TARG the pointer: PointerAgent::DecideIfCarriedAgentShouldBeDropped @004AD3F0, the same unless +0xCE5,
        // which only the ctors write (0), so the same.
        vm.Command("DROP", m =>
        {
            var t = T(m);
            if (w.Carrying.GetCarried(t) is Agent held)
                w.Carrying.TryToBeDropped(held, t, EngineValue.Zero, EngineValue.Zero, true);
        });
        // SEZZ @00450F40: text, TARG invalid is error 7, then TARG's vtable +0x14 SpeakSentence. A creature
        // (Creature::SpeakSentence @00418E40) calls LinguisticFaculty::Say(text), so script 126 fires for everyone.
        // Any other agent (Agent::SpeakSentence @0048C2F0) only plays its voice's syllables.
        vm.Command("SEZZ", m =>
        {
            var text = m.FetchString();
            var t = T(m);
            if (C(t) is Anima.C2E.Life.Creature c) c.Say(text);
            else w.Voices.Speak(t, text);
        });
        // SAYN @0045C4E0: LinguisticFaculty::ExpressNeed(-1, 4)
        vm.Command("SAYN", m => CT(m).ExpressNeed(-1, 4));
        // WALK @0045B9C0 → SkeletalCreature::Walk @0042D0D0: the gait animation, in the facing DIRN set
        vm.Command("WALK", m => w.Actions.WalkGait(CT(m), BT(m)));
        // BYIT @0045BF20: CanReachIt (vtable +0x150) on its own current "it", not _IT_
        vm.Int("BYIT", m => { var c = CT(m); return w.Actions.ByIt(c, w.It(c)) ? 1 : 0; });
        // DONE @0045BF40: MotorFaculty +0x1C (the running involuntary action) = -1
        vm.Command("DONE", m => CT(m).Motor.Involuntary = -1);
        // ATTN @0045C780: MotorFaculty +0x14, the attention last acted on
        vm.Int("ATTN", m => CT(m).Motor.LastAttention);
        // LTCY @0045C390: action 0-7 (else run error 0x56), a random latency between min and max either way round
        vm.Command("LTCY", m =>
        {
            int i = m.FetchInt(), lo = m.FetchInt(), hi = m.FetchInt();
            if (i is < 0 or > 7) throw new CaosRunError(0x56, $"LTCY {i}");
            byte v = (byte)m.Host.Rand(Math.Min(lo, hi), Math.Max(lo, hi));
            CT(m).Motor.Latency[i] = v;
        });
        // SORQ @00464BD0: Scriptorium::FindScript (with its fallbacks) finds one
        // SORC @00464A30: the exact script's source text (run error 0xE when none; "" when it kept no debug info)
        vm.String("SORC", m =>
        {
            int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt(), e = m.FetchInt();
            var sc = m.World.Scriptorium.FindExact(f, g, s, e);
            if (sc == null) throw new CaosRunError(0xe, $"SORC {f} {g} {s} {e}", f, g, s, e);
            return sc.Source.EndsWith("\r\n") ? sc.Source[..^2] : sc.Source.EndsWith('\n') ? sc.Source[..^1] : sc.Source;   // DS's text stops before the line break ahead of ENDM
        });
        vm.Int("SORQ", m => { int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt(), e = m.FetchInt(); return m.World.Scriptorium.Exists(f, g, s, e) ? 1 : 0; });
        // CAGE @0045D410: LifeFaculty +0x48, the life stage
        vm.Int("CAGE", m => CT(m).Life.Stage);
        vm.Int("TAGE", m => CT(m).Life.Age);    // @0045DE60: the life faculty's +50
        // RTIF real_time format @0046A400: strftime(localtime(&time), format). RTIM (not DS-used) is unported.
        vm.String("RTIF", m =>
        {
            int time = m.FetchInt();
            return C2ECaos.Strftime(m.FetchString(), DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime);
        });
        // MATE @0045C4B0: ReproductiveFaculty::DonateSperm to its "it"
        vm.Command("MATE", m => CT(m).DonateSperm());
        // NOHH @0045BBA0: with a TARG, the creature TARG's StopHoldingHandsWithThePointer(OWNR, 0, 0)
        vm.Command("NOHH", m => { if (m.Targ != null) { CT(m); w.StopHoldingHands(T(m), m.Owner == null ? null : C2ECaos.A(m.Owner), EngineValue.Zero, EngineValue.Zero); } });
        // FORF @0045E190: SensoryFaculty::SetCreatureActingUponMe, for a creature or the pointer only
        vm.Command("FORF", m =>
        {
            var c = CT(m);
            var a = m.FetchAgent();
            if (a != null && (C2ECaos.A(a).Kind == Kind.Creature || C2ECaos.A(a).Id == C2EWorld.HandId))
                c.SetCreatureActingUponMe(C2ECaos.A(a).Id);
        });
        // LIKE @0045E220: LinguisticFaculty::ExpressOpinion(agent, 4), for a creature or the pointer only
        vm.Command("LIKE", m =>
        {
            var c = CT(m);
            var a = m.FetchAgent();
            if (a != null && (C2ECaos.A(a).Kind == Kind.Creature || C2ECaos.A(a).Id == C2EWorld.HandId))
                c.ExpressOpinion(C2ECaos.A(a).Id, 4);
        });
        // UNCS @0045C710: LifeFaculty::SetWhetherUnconscious(n > 0)
        vm.Command("UNCS", m => { int n = m.FetchInt(); CT(m).SetWhetherUnconscious(n > 0); });
        vm.Int("UNCS", m => CT(m).Life.State == Anima.C2E.Life.LifeState.Unconscious ? 1 : 0);
        vm.Command("HAIR", m => { int n = m.FetchInt(); Skel(m)?.AddHair(n); });
        vm.Command("WEAR", m => { int part = m.FetchInt(), item = m.FetchInt(), layer = m.FetchInt(); if (Skel(m) is { } s) Wear(s, part, item, layer); });
        vm.Command("BODY", m => { int item = m.FetchInt(), layer = m.FetchInt(); Outfit(m, item, layer); });
        vm.Int("BODY", m => { int part = m.FetchInt(); return Skel(m)?.Worn(part) ?? -1; });
        vm.Command("NUDE", m => Outfit(m, -1, -1));
        // MIRA @00457D60: TARG's DrawMirrored (vtable +0xF8). A simple agent (@00494B50) flips its image and keeps the flag,
        // without an image neither; a compound (@004A6430) flips the parts it has and keeps the flag. A creature has no
        // parts, and its next SetViewAndImage redraws it unflipped. The pointer has an image.
        vm.Command("MIRA", m =>
        {
            bool on = m.FetchInt() != 0;
            var a = T(m);
            if (a.Kind is Kind.Creature or Kind.Hand) { a.Mirrored = on; return; }
            var sa = S(m);
            if (sa.A.Simple && !sa.A.Parts.ContainsKey(0)) return;
            foreach (var p in sa.A.Parts.Values) p.Mirrored = on;
            a.Mirrored = on;
        });
        // IntegerRV_MIRA @00457CE0: the flag
        vm.Int("MIRA", m => T(m).Mirrored ? 1 : 0);
        // FACE @0045BED0: SkeletalCreature::SetFacialExpression @0042F610 (+0x147D, a byte), shown at the next head refresh
        vm.Command("FACE", m => { int n = m.FetchInt(); CT(m).State.FacialExpression = (byte)n; });
        // FACE r-values: GetOverlayIndex(0) @0042C5F0 = the head's image (+0x135C → +0x14) → its 16-block + 9 (@0045BE30);
        // the string (@0045BE60) is GetBodyPartFileName(0) @0042CD50 → BodyPart::GetBodyPartFileName @00422A50, the head's
        // sprite stem +0x264 (Skeleton.HeadStem)
        vm.String("FACE", m =>
        {
            CT(m);
            return w.Bodies.TryGetValue(T(m).Id, out var fb) && fb.Skel != null ? fb.Skel.HeadStem : "";
        });
        vm.Int("FACE", m =>
        {
            CT(m);
            int img = w.Bodies.TryGetValue(T(m).Id, out var fb) && fb.Skel != null ? fb.Skel.HeadImage : 0;
            return ((img + ((img >> 31) & 15)) >> 4) * 16 + 9;
        });
        // NORN @0045CD90: World::SetSelectedCreature; a valid non-creature is run error 0x1F, null clears it
        vm.Command("NORN", m =>
        {
            var a = m.FetchAgent();
            if (a == null) { w.SetSelectedCreature(0); return; }
            if (C(C2ECaos.A(a)) == null) throw new CaosRunError(0x1F, "NORN: not a creature");
            w.SetSelectedCreature(C2ECaos.A(a).Id);
        });
        vm.Command("WPAU", m => w.WorldPaused = m.FetchInt() == 1);   // @004691D0 (World+0x7ABC)
        vm.Int("WPAU", _ => w.WorldPaused ? 1 : 0);                   // @00469200
        vm.Agent("IITT", m => w.It(CT(m)) is var it && it != 0 ? h.Of(it) : null);   // @0045D8B0 GetItAgent of TARG
        vm.Agent("NORN", _ =>w.SelectedCreature == 0 ? null : h.Of(w.SelectedCreature));   // @00455CE0 GetSelectedCreature
        // MTOC @0045DE80: AgentManager::FindCreatureAgentForMoniker @004A22F0 (first creature in the collection with
        // that moniker; "" or none gives NULL)
        vm.Agent("MTOC", m => w.FindCreatureForMoniker(m.FetchString()) is { } c ? h.Of(c.State.Self) : null);
        // MTOA @0045DF50: AgentManager::FindAgentForMoniker @004A2400 (any agent whose genome slots hold the moniker)
        vm.Agent("MTOA", m => w.AgentHoldingMoniker(m.FetchString()) is { } a ? h.Of(a.Id) : null);
    }

    // --- creature script commands (the engine's CreatureHandlers)
    Body BT(CaosMachine m) { CT(m); return w.Bodies[T(m).Id]; }
    // Drawing state (68c). HAIR @0045BC60, WEAR @0045BD80 (part, item, layer), BODY @0045BDD0 (item, layer, all 17 parts:
    // WearOutfit @0042C950), BODY r-value @0045BD50 (part), NUDE @0045BE10 = BODY -1 -1
    Skeleton? Skel(CaosMachine m) { CT(m); return w.Bodies.TryGetValue(T(m).Id, out var b) ? b.Skel : null; }
    // BodyPartOverlay::SetOverlay stores the item, then Sprite::SetBitmap @00489330 asks the overlay gallery for image
    // item*16 + view base; past the end of the part's file that throws "out of range sprite", the item staying stored
    // (live). WearOutfit goes head first, so BODY stops at the first part whose file is too short.
    void Wear(Skeleton s, int part, int item, int layer)
    {
        s.Wear(part, item, layer);
        if (part >= 0 && part < BodySprites.Parts && item != -1 && layer is >= 0 and < 4 && !s.HasOverlayImage(part, item))
            throw new CaosRunError(CaosRunError.BasicException, "Tried to get out of range sprite");
    }
    void Outfit(CaosMachine m, int item, int layer)
    {
        if (Skel(m) is not { } s) return;
        for (int p = 0; p < BodySprites.Parts; p++) Wear(s, p, item, layer);
    }
    // LOCI @0045CED0 / @0045CF50: type organ tissue id → Creature::GetLocusAddress (faculty interface +0x2C);
    // the command fetches the value after the lookup. A null locus is run error 0x52 (ours returns the dummy).
    Anima.C2E.Life.LocusRef Locus(CaosMachine m)
    {
        int k = m.FetchInt(), o = m.FetchInt(), t = m.FetchInt(), l = m.FetchInt();
        var r = CT(m).GetLocusAddress(k, o, t, l);
        return r.IsNull ? throw new CaosRunError(0x52, "LOCI: no such locus") : r;
    }
}
