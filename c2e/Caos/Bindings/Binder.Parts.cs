using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterParts()
    {
        WorldBindings.Register(vm, h);
        NetOps.Register(vm, h);
        vm.Command("NEW: SIMP", m => New(m, true));
        vm.Command("NEW: COMP", m => New(m, false));
        // PAT: MOVE @0045AC30 (part x y): CompoundAgent::MovePart @004A6660 moves an existing part, silently ignoring an
        // unknown one; a simple agent is run error 10.
        vm.Command("PAT: MOVE", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: MOVE on a simple agent");
            int part = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();
            if (S(m).A.Parts.TryGetValue(part, out var ip)) (ip.RelX, ip.RelY) = (x, y);
        });
        // PAT: GRPH @0045A560 (UIGraph): part sprite first x y plane values.
        vm.Command("PAT: GRPH", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: GRPH on a simple agent");
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();
            int plane = m.FetchInt(), values = m.FetchInt();
            CheckImage(sprite, first);
            S(m).AddPart(part, new ImagePart(sprite, first, NumImages(sprite, first, 0), x, y) { Plane = plane, Graph = new GraphPart(values) });
        });
        // GRPL @00459390 / GRPV @004594d0 act on part m.Part (run error 0x14 unknown, 0x58 not a graph).
        vm.Command("GRPL", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "GRPL on a simple agent");
            int r = m.FetchInt(), g = m.FetchInt(), b = m.FetchInt();
            float lo = m.FetchFloat(), hi = m.FetchFloat();
            if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
            var gr = (S(m).A.Parts.TryGetValue(m.Part, out var gp) ? gp.Graph : null) ?? throw new CaosRunError(0x58, "part is not a graph");
            gr.AddLine(r, g, b, lo, hi);
        });
        vm.Command("GRPV", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "GRPV on a simple agent");
            int line = m.FetchInt();
            float v = m.FetchFloat();
            if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
            var gr = (S(m).A.Parts.TryGetValue(m.Part, out var gp) ? gp.Graph : null) ?? throw new CaosRunError(0x58, "part is not a graph");
            gr.AddValue(line, v);
        });
        vm.Command("PAT: DULL", m =>                     // part sprite first x y plane
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: DULL on a simple agent");   // @00459A50: IsCompoundAgent, run error 10, before any fetch
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();   // isiddi: FetchFloatRV, a fractional x/y is kept
            int plane = m.FetchInt();                    // relative to the agent's; display only
            CheckImage(sprite, first);
            int count = NumImages(sprite, first, 0);     // SubCommand_PAT_DULL @00459A50: CompoundPart(..., 0)
            S(m).AddPart(part, new ImagePart(sprite, first, count, x, y) { Plane = plane });
        });
        // PAT: CMRA @0045A7C0 (CameraPart): part sprite first x y plane viewW viewH camW camH; camW/camH cut to at most
        // viewW/viewH. The image as PAT: DULL's; its RemoteCamera (MainCamera.CreateRemote) sits at the part's ROUNDed
        // relative x/y. RemoteCamera::RemoteCamera @0057F680: that point inside a metaroom → ChangeMetaRoom(its
        // background, -1, -1, not centred), then SetPosition @0057C9B0 puts X/Y back (view area left as normalised).
        // The new camera joins the remote list's end (ours: C2EWorld's part walk, agent order).
        vm.Command("PAT: CMRA", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: CMRA on a simple agent");
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();
            int plane = m.FetchInt();
            int viewW = m.FetchInt(), viewH = m.FetchInt(), camW = m.FetchInt(), camH = m.FetchInt();
            if (viewW < camW) camW = viewW;
            if (viewH < camH) camH = viewH;
            CheckImage(sprite, first);
            int cx = CaosFormat.RoundToInt(x), cy = CaosFormat.RoundToInt(y);
            var c = MainCamera.CreateRemote(cx, cy, viewW, viewH, camW, camH, w.Cameras.Main?.ScreenW ?? viewW, w.Cameras.Main?.ScreenH ?? viewH);
            if (w.Map.MetaRoomIdAt(cx, cy, out int rm) && w.Map.MetaRoomLocation(rm, out int bx, out int by, out int bw, out int bh))
            {
                c.DoChangeMetaRoom(bx, by, bx + bw - 1, by + bh - 1, -1, -1, false);
                (c.X, c.Y) = (cx, cy);
            }
            S(m).AddPart(part, new ImagePart(sprite, first, NumImages(sprite, first, 0), x, y) { Plane = plane, Camera = c });
            w.Cameras.RemoteList.Add((T(m).Id, part));    // MainCamera::CreateCamera appends (a failed AddPart deletes it again)
        });
        // PAT: BUTT @00459CF0 (UIButton): part sprite first count x y plane hover-anim message option. The hand
        // clicks it (Pointer.LeftClick); creatures don't. The hover animation (UIButton @004B4BF0 copies it to
        // +0x40, unvalidated) plays while the pointer is over the button (Pointer.ButtonTick).
        vm.Command("PAT: BUTT", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: BUTT on a simple agent");
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt(), count = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();
            int plane = m.FetchInt();
            var hover = m.FetchBytes();                  // hover animation
            int msg = m.FetchInt();
            bool pixel = m.FetchInt() != 0;              // option: hit test on solid pixels
            CheckImage(sprite, first);
            S(m).AddPart(part, new ImagePart(sprite, first, NumImages(sprite, first, count), x, y) { ButtonMessage = msg, ButtonPixel = pixel, PixelPerfect = pixel, Plane = plane, HoverAnim = hover });
        });
        // PAT: TEXT (UIText @00459FD0): part sprite first x y plane flag font; held like PAT: FIXD (the text isn't drawn).
        vm.Command("PAT: TEXT", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: TEXT on a simple agent");
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();
            int plane = m.FetchInt();
            int msg = m.FetchInt();                      // message number (UIText +0xB4): Enter sends it
            string font = m.FetchString();
            CheckImage(sprite, first);
            // UIText ctor @004B6760 sets flags 0xF (a text entry part, which FCUS accepts), unlike UITextPart
            var fp = new ImagePart(sprite, first, 1, x, y) { Plane = plane, Text = new TextPart { Font = font, Entry = true, Message = msg } };
            fp.Retint(Bitmaps(fp));
            fp.Tint = null;                              // the entity is a plain image; the clone is the text layer
            S(m).AddPart(part, fp);
        });
        // PAT: FIXD (UIFixedText): part sprite first x y plane font-sprite. Held as its image, as save import holds
        // text parts; the text isn't kept or drawn (without the part the HoverDoc's `gsub cck` stopped after
        // `new: comp 1 1 170` and made a new Creature Care Kit on every timer tick, 10,000 by tick 28k).
        vm.Command("PAT: FIXD", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: FIXD on a simple agent");
            int part = m.FetchInt();
            string sprite = m.FetchString();
            int first = m.FetchInt();
            float x = m.FetchFloat(), y = m.FetchFloat();   // SubCommand_PAT_FIXD @0045A2A0: FetchFloatRV
            int plane = m.FetchInt();
            string font = m.FetchString();               // font sprite (+0x38; FindLineStarts loads it as <font>.s16)
            CheckImage(sprite, first);
            // UIPartWithClonedImage @004B55C0 → ClonedEntityImage @00578680 (first, 1 image): its count is the whole
            // gallery's, as after TINT, so POSE n reaches first + n (speech bubbles 1 2 9: `pose va95` with 0 or 1)
            var fp = new ImagePart(sprite, first, 1, x, y) { Plane = plane, Text = new TextPart { Font = font } };
            fp.Retint(Bitmaps(fp));
            fp.Tint = null;                              // as PAT: TEXT
            S(m).AddPart(part, fp);
        });
        // FRMT @004591E0: 7 ints (left/top/right/bottom margin, line and character spacing, justification), then a
        // compound TARG (run error 10), ValidatePart (0x14) and a text part (flag bit 4, else 0x4F); copied to
        // TextAttributes +0x68 as is, no relayout (the next SetText lays out with them; layout is display only).
        vm.Command("FRMT", m =>
        {
            var f = new int[7];
            for (int i = 0; i < 7; i++) f[i] = m.FetchInt();
            if (!IsCompound(T(m))) throw new CaosRunError(10, "FRMT on a non-compound agent");
            if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
            if (P(m).Text is null) throw new CaosRunError(0x4F, "FRMT: not a text part");
            P(m).Text!.Format = f;
        });
        // PTXT @00458D60: the string, then the checks; vtable +0x40 SetText (UIFixedText::SetText @004B8BB0).
        vm.Command("PTXT", m =>
        {
            string s = m.FetchString();
            var t = TextOf(m);
            var (lw, lh, g) = Layout(P(m));
            t.SetText(s, lw, lh, g);
        });
        // PTXT r-value @00459820: GetText (+0x28, format codes stripped); "" for a part that isn't text.
        vm.String("PTXT", m => TextOf(m, true)?.Text ?? "");
        // UFOS @00462B00 = OperatingSystemString @0053D470: "Windows " + (3.1 | 95/98 | NT/2000 | Unknown by platform id) + " " +
        // major.minor + " build " + build + " (" + service pack text + ")" from GetVersionExA. A manifest-less exe on Windows 10/11
        // is told 6.2 build 9200 (what DS prints here), so that is the fixed value.
        vm.String("UFOS", _ => "Windows NT/2000 6.2 build 9200 ()");
        vm.Int("NPGS", m => { var t = TextOf(m); var (lw, lh, g) = Layout(P(m)); return t.PageCount(lw, lh, g); });
        vm.Int("PAGE", m => TextOf(m).CurrentPage);
        vm.Command("PAGE", m =>
        {
            T(m);                                        // @004590D0: the TARG check comes before the fetch
            int p = m.FetchInt();
            var t = TextOf(m);
            var (lw, lh, g) = Layout(P(m));
            t.SetCurrentPage(p, lw, lh, g);
        });
        // PAT: KILL @0045AAA0 -> CompoundAgent::DestroyPart @004A4E00: part <= 0, past the vector or an empty slot do
        // nothing (no error, part 0 included); else the part is deleted and its slot nulled. The vector is then cut after
        // the last occupied slot (a size change only; our Parts map has no empty slots).
        vm.Command("PAT: KILL", m =>
        {
            if (S(m).A.Simple) throw new CaosRunError(10, "PAT: KILL on a simple agent");
            int part = m.FetchInt();
            if (part > 0 && S(m).A.Parts.Remove(part)) w.Cameras.RemoteList.Remove((T(m).Id, part));   // ~EntityImageWithEmbeddedCamera → RemoveCamera
        });
        // PLNE @00456250: SetNormalPlane (vtable +0xa0) with the current PART. SimpleAgent @004B44E0: +0xCB8, then
        // ChangePhysicalPlane (re-planes what it carries); CompoundAgent @004A5A10: nothing for an invalid part
        // (ValidatePart @004A5C00), else SetPlane @004A5920 (part 0: every part re-planed, +0xCC8; Vehicle @004BBAE0 also
        // the passengers); part n sets its image's plane, then SussPlane @004A6A40 puts it back to part 0's + its
        // relative plane: no change. A creature's normal plane (+0x13AC) is not PLNE's.
        vm.Command("PLNE", m =>
        {
            var a = T(m); int p = m.FetchInt();
            if (a.Kind == Kind.Creature) { a.Plane = p; return; }
            if (IsCompound(a) && (m.Part != 0 || !S(m).A.Parts.ContainsKey(0))) return;
            a.NormalPlane = p;
            w.Placement.ChangePhysicalPlane(a, p);
        });
        // PLNE r-value @004566C0: GetPlane (vtable +0x80) with the current PART. CompoundAgent @004A58C0: 0 for an invalid
        // part, part 0's plane, else part n's minus part 0's (its relative plane, PAT:'s).
        vm.Int("PLNE", m =>
        {
            var a = T(m);
            if (!IsCompound(a)) return a.Plane;
            var parts = S(m).A.Parts;
            if (m.Part < 0 || !parts.TryGetValue(m.Part, out var part) || !parts.ContainsKey(0)) return 0;
            return m.Part == 0 ? a.Plane : part.Plane;
        });
        // DisplayHandlers::Command_TINT @00461560: five ints, then invalid TARG = error 7; the Tint virtual (+0x84) recolours
        // images only (presentation); the creature's TintManager (+0x1394, TINT r-value) is not touched
        // The Tint virtual does change state though: Simple @004B4520 (+0xB44 image) / Compound @004A6390 (the PART's image,
        // an invalid part nothing) clone the image: ImagePart.Retint. A creature's part list is empty: nothing.
        vm.Command("TINT", m =>
        {
            var tint = new short[5];
            for (int k = 0; k < 5; k++) tint[k] = (short)m.FetchInt();
            // red, green and blue all -1: a clone without a tint table
            if (tint is [-1, -1, -1, ..]) tint = ImagePart.NeutralTint;
            var t = T(m);
            if (t.Kind == Kind.Creature || S(m) is not { } sa) return;
            if (sa.A.Simple ? sa.A.Parts.ContainsKey(0) : m.Part >= 0 && sa.A.Parts.ContainsKey(m.Part))
            {
                var p = P(m);
                if (Bitmaps(p) is var n && n != int.MaxValue) p.Retint(n, false, tint);
            }
        });
        // TINO @004616A0: five ints, invalid TARG = error 7, then always BuildTintTable and Tint(table, part, true): as TINT
        // (no -1 -1 -1 shortcut) but the new image has count 1 and pose 0 (Retint reset). A text part is the exception:
        // UIPartWithClonedImage::Tint @004B9F00 passes false on, so TINO is TINT there
        vm.Command("TINO", m =>
        {
            var tint = new short[5];
            for (int k = 0; k < 5; k++) tint[k] = (short)m.FetchInt();
            var t = T(m);
            if (t.Kind == Kind.Creature || S(m) is not { } sa) return;
            if (sa.A.Simple ? sa.A.Parts.ContainsKey(0) : m.Part >= 0 && sa.A.Parts.ContainsKey(m.Part))
            {
                var p = P(m);
                if (p.Text == null) p.Retint(0, true, tint);
                else if (Bitmaps(p) is var n && n != int.MaxValue) p.Retint(n, false, tint);
            }
        });
        // AgentHandlers::IntegerRV_TINT @00458810: GetSkeletalCreatureTarg @004C7460 (7 / 0x3E), GetTintValues @0042F520 →
        // TintManager +0x20004.. (bytes): 1 red, 2 green, 3 blue, 4 rotation, 5 swap, else -1
        vm.Int("TINT", m =>
        {
            int n = m.FetchInt();
            var c = CT(m);
            int[] t = w.Bodies.TryGetValue(T(m).Id, out var tb) && tb.TintStage >= 0
                ? BodySprites.TintGenes(c.GenomeData, c.Life.Sex, c.Life.Variant, tb.TintStage) : [128, 128, 128, 128, 128];
            return n is >= 1 and <= 5 ? t[n - 1] : -1;
        });
        // SHOW @004577F0: 0 → vtable +0x64 Hide, else +0x68 Show. Agent::Show @0048EBC0 links the primary entity,
        // CompoundAgent::Show @004A5830 every part (CompoundPart::Show @004A6D60); display only, the flag is
        // saved per part (ImagePart.Hidden). A creature's body isn't parts here: not ported for creatures.
        vm.Command("SHOW", m =>
        {
            bool show = m.FetchInt() != 0;
            if (m.Target != null && h.Of(C2ECaos.A(m.Target)) is ScriptedAgent sa)
                foreach (var p in sa.A.Parts.Values) p.Hidden = !show;
        });
        vm.Command("KILL", m =>
        {
            // Command_KILL @00451AE0: the pointer is never killed; the owner only gets +0xB7D and StopAllScripts
            // (UpdateAllAgents kills it after its turn); any other agent goes through KillAgent at once
            var a = m.FetchAgent() ?? throw new CaosRunError(CaosRunError.NullAgentHandle, "KILL of an invalid agent");
            var ag = C2ECaos.A(a);
            if (ag.Id == C2EWorld.HandId) return;
            if (m.Owner == a) { ag.Dying = true; ((ScriptedAgent)a).Scripts.StopAll(); return; }
            w.Kill(ag);
        });
    }

    Agent T(CaosMachine m) => C2ECaos.A(m.Target);
    ScriptedAgent S(CaosMachine m) => (ScriptedAgent)m.Target;
    // a CompoundAgent in DS (NEW: COMP / NEW: VHCL), not a creature or the pointer (SimpleAgent)
    static bool IsCompound(Agent a) => a.Kind is not (Kind.Creature or Kind.Hand) && a.Script != null && !a.Simple;
    // the machine's SCAM camera (+0x60), null = the main camera. Approx: DS keeps a raw pointer, ours drops one whose
    // agent is gone
    MainCamera? Cam(CaosMachine m) => m.CamAgent is ScriptedAgent { Alive: true } cs
                                      && cs.A.Parts.TryGetValue(m.CamPart, out var cp) ? cp.Camera : null;
    // EntityImage::Init @00576E10 (from every EntityImage ctor): a count of 0 is the rest of the file (bitmaps - first)
    int NumImages(string sprite, int first, int count) => count != 0 ? count : h.Files.Sprite(sprite).Length - first;
    // Making an entity image shows its first bitmap (EntityImage::Init → SetCurrentBitmap → Gallery::GetBitmap
    // @004839B0, unsigned): a first image outside the file throws. PAT: then adds no part; NEW: shows a dialog
    // ("AgentManager::Create…Agent", ours none), makes no agent and fails on the NULL TARG (live, 68d).
    bool BadImage(string sprite, int first) => h.Files.Sprite(sprite) is { Length: > 0 } f && (uint)first >= (uint)f.Length;
    void CheckImage(string sprite, int first)
    {
        if (BadImage(sprite, first)) throw new CaosRunError(CaosRunError.BasicException, "Tried to get out of range sprite");
    }
    ImagePart P(CaosMachine m) => S(m) is { A.Simple: true } sa ? sa.Part(0) : S(m).Part(m.Part);
    // vtable +0xE0: CompoundAgent::ValidatePart @004A5C00 (part >= 0 and present); a simple agent's slot is
    // PersistentObject::Write @004061E0 and a creature's ClonedGallery::Write @0047A880, both folded to "true"
    bool ValidPart(CaosMachine m) => S(m).A.Simple || T(m).Kind == Kind.Creature || m.Part >= 0 && S(m).A.Parts.ContainsKey(m.Part);
    // Sprite::GetBitmapCount: DS's NEW: fails on a missing file, so every DS image has its sprite; ours without the
    // install's images doesn't bound by it
    int Bitmaps(ImagePart p) => p.Cloned?.Length ?? (h.Files.Sprite(p.Sprite) is { Length: > 0 } f ? f.Length : int.MaxValue);
    // GetBaseImage (vtable +0xD8): -1 for a compound's invalid part. Not ported: a creature's (CompoundAgent's on its
    // part 0 image, which ours doesn't hold): P throws there.
    int BaseImage(CaosMachine m) => !ValidPart(m) ? -1 : P(m).Base;
    Anima.C2E.Life.Creature? C(Agent a) => w.Creatures.GetValueOrDefault(a.Id);
    // an r-value in whichever table caos.syntax has it (integer or float)
    void Num(string name, Func<CaosMachine, float> f)
    {
        if (vm.Syntax.Find(CaosSyntax.FloatRV, name) != null) vm.Float(name, f);
        else vm.Int(name, m => CaosFormat.RoundToInt(f(m)));
    }

    // --- making agents: NEW: SIMP / NEW: COMP family genus species sprite count first plane
    void New(CaosMachine m, bool simple, bool vehicle = false)
    {
        int f = m.FetchInt(), g = m.FetchInt(), s = m.FetchInt();
        string sprite = m.FetchString();
        int count = m.FetchInt(), first = m.FetchInt(), plane = m.FetchInt();
        if (BadImage(sprite, first)) throw new CaosRunError(CaosRunError.InvalidTarg, "Attempt to access NULL handle");
        var frames = h.Files.Sprite(sprite);
        var a = new Agent { Id = w.NewUnid(), Kind = C2EWorld.KindFor(f, g, s), Family = f, Genus = g, Species = s,
                            Category = C2EWorld.CategoryFor(f, g), Scripted = true, Attr = 0,
                            // Agent::Init @0048C950 defaults: accg 0.3 (+c0c), aero 0 (+c00 = 1.0), elas 100
                            // (+bfc = 1.0), fric 100 (+bf8 = 0), perm 50 (+c08); stored in engine form
                            Accg = 0.3f, Aero = 1, Elas = 1, Fric = 0, Perm = 50, ElasN = 100, FricN = 100,
                            Moving = true,                       // Agent::Init @0048CBD3: +0xC10 = 0, not at rest
                            InvalidPosition = true,              // Agent::Init: +0xC4C, until MVTO/MVSF/a pick-up
                            X = -9876f, Y = -9876f };            // Agent::Init: position (0xC61A5000, checked live)
        if (first < frames.Length) { a.W = frames[first].W; a.H = frames[first].H; }
        w.Add(a);
        a.Plane = a.NormalPlane = plane;
        if (a.Kind == Kind.Fruit) w.FruitGrown++;
        var sa = h.Of(a);
        sa.A.Parts[0] = new ImagePart(sprite, first, NumImages(sprite, first, count));
        sa.A.Simple = simple;
        if (vehicle)
        {
            // Vehicle::Init @004BB6F0: the cabin covers the agent, cabin plane 1, no capacity, CABV -1, attr 8
            sa.A.Vehicle = new Cabin { Right = (float)a.W, Bottom = (float)a.H, Plane = 1, Cabv = -1 };
            a.Attr = 8;
        }
        // NEW: COMP @00451410 sets PART 0 (+0x84); both then TARG it and run event 10 (vtable +0xC0
        // ExecuteScriptForEvent, FROM/P1/P2 0; NEW: SIMP @00451010)
        if (!simple) m.Part = 0;
        m.Targ = sa;
        sa.Scripts.Execute(10, CaosVar.Of(0), CaosVar.Of(0), CaosVar.Of(0));
    }
    // The text part checks PTXT/NPGS/PAGE share (@00458D60, @00458ED0, @00458FD0, @004590D0): a compound TARG (run
    // error 10), ValidatePart (0x14), a text part (flag +0x1C bit 4, else 0x4F; the r-value PTXT gives "" instead).
    TextPart TextOf(CaosMachine m, bool orNull = false)
    {
        if (!IsCompound(T(m))) throw new CaosRunError(10, "not a compound agent");
        if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
        if (P(m).Text is { } t) return t;
        if (orNull) return null!;
        throw new CaosRunError(0x4F, "not a text part");
    }
    // The layout's inputs: the part's current bitmap size (ClonedEntityImage +0x200/+0x204, SetCurrentBitmap @005774F0)
    // and the font sprite's frame sizes (Sprite::MeasureString @00489CF0).
    (int w, int h, (int W, int H)[] g) Layout(ImagePart p)
    {
        var f = h.Files.Sprite(p.Sprite);
        int k = p.First + p.Image;
        var (iw, ih) = k >= 0 && k < f.Length ? (f[k].W, f[k].H) : (0, 0);
        return (iw, ih, h.Files.Sprite(p.Text!.Font).Select(x => (x.W, x.H)).ToArray());
    }
}
