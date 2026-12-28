using Anima.C2E.Caos;

namespace Anima.C2E.Caos;

sealed partial class Binder
{
    void RegisterImages()
    {
        vm.Agent("CARR", m => T(m).Carrier != 0 ? h.Of(T(m).Carrier) : null);

        // --- images and animation
        vm.Command("PART", m => m.Part = m.FetchInt());
        // PART r-value @0045AB60: TARG not compound = run error 10; else whether part n exists (vtable +0xE0)
        vm.Int("PART", m => { int n = m.FetchInt(); var sa = S(m); if (sa.A.Simple) throw new CaosRunError(10, "not a compound agent"); return sa.A.Parts.ContainsKey(n) ? 1 : 0; });
        vm.Command("POSE", m =>
        {
            if (T(m).Kind == Kind.Creature)
            {   // SkeletalCreature::ShowPose @0042B560: holding hands with the pointer (+0x1398) → true, nothing done;
                // 0..255 → ResetAnimationString (vtable +0x54 through +0xCCC) + SetTargetPoseString(table row), true;
                // else false → Command_POSE's run error 0x6A. Nothing re-applies the pose: the empty string holds it.
                int n = m.FetchInt();
                w.Bodies.TryGetValue(T(m).Id, out var cb);
                if (cb?.HoldingHands == true) return;
                if (n is < 0 or >= 256)
                    throw new CaosRunError(0x6A, $"Pose change failed - new pose {n} on part {m.Part} which has base {BaseImage(m)}", n, m.Part, BaseImage(m));
                if (cb != null)
                {
                    cb.WalkDir = 0; cb.Anim = "";
                    cb.Skel?.ShowPose(n);
                }
                return;
            }
            // Command_POSE @00451E40 → ShowPose (Simple @004B4300, Compound @004A5C40): ValidatePart, ValidatePose, SetPose,
            // and for a simple agent or part 0 the agent takes the new frame's width and height (SetCurrentBitmap
            // @005774F0's +0x200/+0x204, vtable +0xB4/+0xB8). False: run error 0x6A.
            int pose = m.FetchInt();
            if (ValidPart(m) && P(m) is var p && p.ValidatePose(pose, Bitmaps(p)))
            {
                p.SetPose(pose);
                if (S(m).A.Simple || m.Part == 0)
                {
                    T(m).Pose = p.Pose;
                    if (h.Files.Sprite(p.Sprite) is var fr && p.First + p.Image < fr.Length)
                        (T(m).W, T(m).H) = (fr[p.First + p.Image].W, fr[p.First + p.Image].H);
                }
                return;
            }
            throw new CaosRunError(0x6A, $"Pose change failed - new pose {pose} on part {m.Part} which has base {BaseImage(m)}", pose, m.Part, BaseImage(m));
        });
        // IntegerRV_POSE @004557E0 → GetPose (vtable +0xD0; Simple @004B4370, Compound @004A5CF0: -1 for an invalid part)
        vm.Int("POSE", m => !ValidPart(m) ? -1 : P(m).Pose);
        vm.Command("BASE", m =>
        {
            // Command_BASE @00451BC0 → SetBaseImage (vtable +0xD4; Simple @004B4390, Compound @004A5D30 → EntityImage::
            // SetBaseAndCurrentIndex @00577C60). A creature keeps Agent's slot (@00491490, folded: true, nothing done).
            int b = m.FetchInt();
            if (T(m).Kind == Kind.Creature) return;
            if (ValidPart(m) && P(m) is var p && p.SetBase(b, Bitmaps(p))) return;
            throw new CaosRunError(0x69, $"Base change failed - new base {b} on part {m.Part}", b, m.Part);
        });
        // IntegerRV_BASE @00451C70 → GetBaseImage (vtable +0xD8; Simple @004B43B0, Compound @004A5D70: -1 for an invalid part)
        vm.Int("BASE", m => BaseImage(m));
        // Command_GALL @004552C0: the file is looked up (name + extension, then AgentManager::MakeGalleryPath); missing:
        // ErrorMessageHandler::Show (a display-engine message, no run error) and nothing else. Else SetGallery (vtable
        // +0xEC) with the current PART: Agent @00493340 (simple, part ignored) / CompoundAgent @004A6080 (an invalid part:
        // nothing) re-set the image only when the lower-cased path differs (EntityImage::SetGallery @00577050).
        // Camera shyness is presentation. A creature: nothing (s101 live: its part list is empty, GALL has no effect).
        vm.Command("GALL", m =>
        {
            string sprite = m.FetchString(); int first = m.FetchInt();
            var a = T(m);
            if (h.Files.Sprite(sprite).Length == 0) { w.Note($"GALL: no gallery \"{sprite}\" for agent {a.Id}"); return; }
            if (a.Kind == Kind.Creature) return;
            var sa = S(m);
            int part = sa.A.Simple ? 0 : m.Part;
            if (part < 0 || !sa.A.Parts.TryGetValue(part, out var p)) return;
            if (!string.Equals(p.Sprite, sprite, StringComparison.OrdinalIgnoreCase)) p.SetGallery(sprite, first);
        });
        // StringRV_GALL @00455600: GetGallery (vtable +0xF0; Agent @00493450, CompoundAgent @004A61C0: empty for an invalid
        // part) is the lower-cased full path; the r-value keeps the file name without its folder and extension.
        vm.String("GALL", m =>
        {
            var a = T(m);
            if (a.Kind == Kind.Creature) return "";
            var sa = S(m);
            int part = sa.A.Simple ? 0 : m.Part;
            return part >= 0 && sa.A.Parts.TryGetValue(part, out var p) ? p.Sprite.ToLowerInvariant() : "";
        });
        // IntegerRV_ABBA @00451CF0: GetAbsoluteBase (vtable +0xDC; SimpleAgent @004B43D0, CompoundAgent @004A5DB0: -1 for an
        // invalid part) = EntityImage::GetAbsoluteBaseImage @005781F0, +0x1C (the first image).
        vm.Int("ABBA", m =>
        {
            var a = T(m);
            if (a.Kind == Kind.Creature) return -1;
            var sa = S(m);
            int part = sa.A.Simple ? 0 : m.Part;
            return part >= 0 && sa.A.Parts.TryGetValue(part, out var p) ? p.First : -1;
        });
        vm.Command("FRAT", m =>
        {
            // Command_FRAT @00452020: 1..255 (run error 0x6C), ValidatePart (0x14), then SetFrameRate (Simple @004B4820,
            // Compound @004A5B80 → CompoundPart @004A6CF0 → EntityImage @00577B60); a creature's part 0 isn't drawn by us
            int r = m.FetchInt();
            if (r < 1 || r > 255) throw new CaosRunError(0x6C, $"Frame rate {r} out of range 1 to 255", r);
            if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
            if (T(m).Kind != Kind.Creature) P(m).SetFrameRate(r);
        });
        vm.Command("ANIM", m => SetAnimBytes(m, m.FetchBytes()));
        vm.Command("ANMS", m =>
        {
            string text = m.FetchString();
            var items = System.Text.RegularExpressions.Regex.Matches(text, @"\S+");
            if (items.Count == 0) throw new CaosRunError(0x42, text, text);
            var bytes = new byte[items.Count];
            for (int i = 0; i < bytes.Length; i++)
            {
                if (!int.TryParse(items[i].Value, out int v)) throw new CaosRunError(0x42, text, text);
                if (v < 0 || v > 255) throw new CaosRunError(0x43, text);
                bytes[i] = (byte)v;
            }
            SetAnimBytes(m, bytes, text);
        });
        // Command_OVER @00452340: ValidatePart (vtable +0xE0, run error 0x14), then IsAnimOver (vtable +0xCC): unblock or block
        vm.Command("OVER", m =>
        {
            if (!ValidPart(m)) throw new CaosRunError(0x14, $"Part identifier {m.Part} is invalid", m.Part);
            bool over = T(m).Kind != Kind.Creature ? P(m).AnimOver
                : !w.Bodies.TryGetValue(T(m).Id, out var cb) || cb.Skel is not Skeleton sk || sk.AnimOver;   // AnimOver @0042B520
            if (over) m.UnBlock(); else m.Block();
        });
    }

    // ANIM (Command_ANIM @00451F20, bytes) and ANMS (Command_ANMS @00452120: the same bytes from a string the Lexer reads as
    // integers: any other item is run error 0x42, outside 0-255 is 0x43, an empty string 0x42; a failed SetAnim is 0x6D).
    void SetAnimBytes(CaosMachine m, byte[] bytes, string? fromString = null)
    {
        if (T(m).Kind != Kind.Creature)
        {   // → SetAnim (vtable +0xC4; Simple @004B42B0, Compound @004A5B40 → CompoundPart
            // @004A6CB0; UIButton @004B51A0 also keeps a copy for its hover image): ValidateAnim, then SetAnim. False: 0x6B.
            if (ValidPart(m) && P(m) is var p && p.ValidateAnim(bytes, Bitmaps(p)))
            {
                p.SetAnim(bytes);
                if (p.HoverAnim != null) p.ButtonAnim = bytes;   // UIButton::SetAnim: the copy the pointer's leaving restores
                return;
            }
            string failed = $"Anim change failed - on part {m.Part} which has base {BaseImage(m)}";
            throw fromString != null ? new CaosRunError(0x6D, failed, fromString, m.Part, BaseImage(m))
                : new CaosRunError(0x6B, failed, m.Part, BaseImage(m));
        }
        // SkeletalCreature::SetAnim @0042B450: "%03d" per pose, 255 (last only) is 'R'; empty is 013014015016R
        if (w.Bodies.TryGetValue(T(m).Id, out var hb) && hb.HoldingHands) return;   // +0x1398: nothing, no checks
        string s = bytes.Length == 0 ? "013014015016R"
            : string.Concat(bytes.Select((x, i) => x == 255 ? (i == bytes.Length - 1 ? "R" : throw new CaosRunError(CaosRunError.Unsupported, "ANIM: 255 before the end")) : x.ToString("000")));
        if (w.Bodies.TryGetValue(T(m).Id, out var cb)) { cb.WalkDir = 0; cb.Anim = s; cb.Skel?.SetAnimation(s); }
    }
}
