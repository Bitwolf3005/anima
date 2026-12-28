// A creature's skeleton as the engine walks it: poses step one
// notch per part every second tick, the body hangs from the planted (down) foot, and the lower foot
// becomes the planted one. A creature moves only by planting feet; there is no speed anywhere.
using System.Text;

namespace Anima.C2E.Creatures;

public sealed class Skeleton
{
    /// <summary>The 6 chains hung from the body's 6 joints: head, left leg, right leg, left arm, right arm, tail.</summary>
    static readonly int[][] Chains = { new[] { 0 }, new[] { 2, 3, 4 }, new[] { 5, 6, 7 }, new[] { 8, 9 }, new[] { 10, 11 }, new[] { 12, 13 } };
    /// <summary>Frame base per engine direction (0 away, 1 towards the camera, 2 right, 3 left).</summary>
    static readonly int[] DirBase = { 12, 8, 0, 4 };

    SkeletonBody _b;
    readonly byte[][] _poses, _gaits;

    /// <summary>SkeletalCreature::ReloadSkeleton @0042C110 (the next age stage's parts, from PreloadBodyPartsForNextAgeStage
    /// @0042EF90): Body/Limb::Reload copy the new att data (GetBodyData @0042B7F0, GetLimbData @0042BBA0, GetHeadData
    /// @00421650); SetCurrentPoseString @0042AAA0 re-applies the current pose string (+0x13FC: direction, notches; World
    /// +0x7C30, set only while World::Read runs, skips it), so only the layout from the down foot changes here. The
    /// caller runs the rest of UpdateSkeleton @0042AA80 (UpdateFeet). The direction (+0x139A) is set back from the current
    /// string's char 0 (<see cref="PoseDir"/>, never 'X': only non-X chars are copied in), undoing a DIRN no step has taken.</summary>
    public void Reload(SkeletonBody body) { _b = body; Dir = PoseDir; HeadPoseString(); Layout(); }   // +0x364 stays the ctor's

    /// <summary>Direction (+0x139A): 2 right, 3 left.</summary>
    public int Dir = 2;
    /// <summary>The direction char of the current pose string (+0x13FC), as a digit. Only a pose step sets
    /// it; DIRN (and the world's walk direction) sets <see cref="Dir"/> alone, so the turn test and
    /// <see cref="Reached"/>, which read this, still see the old pose's direction.</summary>
    public int PoseDir = 2;
    /// <summary>The notch of parts a..n (+0x13FC).</summary>
    public readonly int[] Notch = new int[14];
    /// <summary>The head part (+0x135C, a CreatureHead): +0x260 mirror (BodyPart ctor's last argument: CreateBodyPart
    /// @0042E340 passes GAME "engine_mirror_creature_body_parts" == 1 (CAOSVar::Get's raw word); BodyPart::Write saves it),
    /// +0x250/+0x254 the view base (BodyPart::SetViewAndImage @00422DD0; +0x254 is not saved), +0x14 the image index
    /// (EntityImage::SetCurrentIndex from CreatureHead::SetHeadImage @00421A70; FACE reads it).</summary>
    public bool HeadMirror;
    /// <summary>The head part's file stem +0x264 (BodyPart::SetBodyPartFileName @00422810: ValidFsp's match, path and
    /// extension cut), set once by the BodyPart ctor at CreateBodyPart with the stage then, never by ReloadSkeleton/ageing;
    /// BodyPart::Read @00422C80 redoes it with age 0 after a load (live: an age-1 norn of ds-start reads "a40f").</summary>
    public string HeadStem = "";
    public int HeadView, HeadViewFlat, HeadImage;
    /// <summary>+0x364 the head sprite's image count (CreatureHead ctor @004211C0; 192 in C2E saves); 0 = unknown.</summary>
    public int HeadImageCount;
    /// <summary>Creature +0x147D (SetFacialExpression @0042F610, FACE) and +0x1480 (SetEyeState @0042F5C0), set before
    /// each step: CreatureHead::SetCurrentPoseString passes them to SetHeadImage.</summary>
    public int Expression, Eyes = 1;

    /// <summary>The head's part of SetCurrentPoseString @0042AAA0: SetViewAndImage(+0x139A) on the head (notch +0x24C),
    /// then CreatureHead::SetCurrentPoseString @004219E0 (ears/hair: presentation) → <see cref="SetHeadImage"/>.</summary>
    public void HeadPoseString()
    {
        int n = Notch[0];
        switch (Dir)
        {
            case 1: HeadView = HeadViewFlat = n + 8; break;
            case 2: HeadView = HeadViewFlat = n; break;
            case 3: HeadView = n + 4; HeadViewFlat = n; break;
            default: HeadView = HeadViewFlat = n + 12; break;
        }
        if (n > 3)
        {
            HeadView = (Dir is 2 or 3) ? (n == 5 ? 12 : 8) : Dir == 0 ? 12 : 8;
            HeadViewFlat = HeadView;
        }
        SetHeadImage();
        BodyPoseString();                                              // every caller applies a whole pose string
        Plot();                                                        // UpdateSkeleton's end
    }

    /// <summary>CreatureHead::SetHeadImage @00421A70 (expression +0x147D, eyes +0x1480): image = view base (+0x254 when
    /// mirrored, else +0x250) + 32·expression + 16·(1 − eyes); the jump table on expression 0..5 (and 2 above 5) only sets
    /// the ears/hair images and +0x147E (HeadEarState; saved by SkeletalCreature, derived here). Out of range (&lt; 0 or ≥ +0x364) DS throws "creature head
    /// sprite out of range" (BasicException): not modelled, the image stays (ledger row 00421A70 partial).</summary>
    /// <summary>+0x147E, set by SetHeadImage's jump table: 3 for expression 4, 1 for 2 and 5, else 2. Derived from Expression
    /// (so the save needs no field).</summary>
    public int HeadEarState => Expression switch { 4 => 3, 2 or 5 => 1, _ => 2 };

    /// <summary>The head's hair state +0x360, 0..2: CreatureHead::TidyHair @00421EA0 steps it down, RuffleHair @00421E70
    /// up (HAIR n: n &gt; 0 tidies n times, n &lt; 0 ruffles).</summary>
    public int Hair;
    public void AddHair(int n) => Hair = (int)Math.Clamp((long)Hair - n, 0, 2);

    /// <summary>The overlay item of each part (as <see cref="BodySprites"/> numbers them) on each layer, -1 none:
    /// BodyPartOverlay +0x18.</summary>
    readonly int[] _clothes = Enumerable.Repeat(-1, BodySprites.Parts * 4).ToArray();

    /// <summary>SkeletalCreature::WearItem @0042CA80 → BodyPartOverlay::SetOverlay @00418870: item -1 takes the layer off,
    /// with layer -1 every layer. A part outside 0..16 is nothing; DS doesn't check the layer (other values write outside
    /// the overlay: not modelled).</summary>
    public void Wear(int part, int item, int layer)
    {
        if (part < 0 || part >= BodySprites.Parts) return;
        if (part is >= 1 and < 14 && layer is >= -1 and < 4)
        {
            if (item == -1 || layer == 0) _layers[part] = 0;           // ShowBitmap(0) hides 1..3
            else if (layer > 0) _layers[part] |= (byte)(1 << layer);
            if (item != -1 && layer == 0) _slot0[part] = item * 16 + View(part);
        }
        if (item == -1 && layer == -1) Array.Fill(_clothes, -1, part * 4, 4);
        else if (layer is >= 0 and < 4) _clothes[part * 4 + layer] = item;
    }

    public int Overlay(int part, int layer) => _clothes[part * 4 + layer];

    // What parts b..n's sprites hold, which only a pose step renews (BodyPart::SetViewAndImage @00422DD0): after DIRN
    // on a zombie they keep the old view. Taking clothes off only shows the sprite's layer 0 (EntityImage::SetOverlayIndex
    // @00577430, Sprite::ShowBitmap @004892A0), which still holds a layer-0 item's image, and hides layers 1..3, worn or
    // not, until then. Head, ears and hair are set every tick. Saved: the view also places the parts.
    readonly int[] _view = Enumerable.Repeat(-1, 14).ToArray();        // +0x250, -1 = not drawn yet
    readonly int[] _frame = new int[14];                               // the base image drawn
    readonly bool[] _flip = new bool[14];
    readonly int[] _slot0 = Enumerable.Repeat(-1, 14).ToArray();       // overlay image in layer 0, -1 = the base
    readonly byte[] _layers = new byte[14];                            // layers 1..3 shown

    void BodyPoseString()
    {
        bool left = HeadMirror && Dir == 3;
        for (int p = 1; p < 14; p++)
        {
            _view[p] = Frame(p);
            _flip[p] = left && p is not (8 or 9 or 10 or 11);
            _frame[p] = _flip[p] && Notch[p] <= 3 ? Notch[p] : _view[p];
            _layers[p] = 0;
            _slot0[p] = -1;
            for (int l = 0; l < 4; l++)
                if (Overlay(p, l) is var item && item != -1)
                    if (l == 0) _slot0[p] = item * 16 + _view[p];
                    else _layers[p] |= (byte)(1 << l);
        }
    }

    /// <summary>Part b..n's held view and the image drawn within the part.</summary>
    public (int view, int frame) Held(int part) => _view[part] >= 0 ? (_view[part], _frame[part]) : (Frame(part), Frame(part));

    /// <summary>A loaded part b..n: the view and image as saved; its worn layers follow the view.</summary>
    public void HoldView(int part, int view, int frame)
    {
        if (part is < 1 or >= 14) return;
        (_view[part], _frame[part], _flip[part]) = (view, frame, HeadMirror && (frame != view || _flip[part] && view > 7));
        if (Overlay(part, 0) is var item && item != -1) _slot0[part] = item * 16 + view;
        Layout();
    }

    public void HoldHeadView(int view) { HeadView = view; SetHeadImage(); Plot(); Layout(); }

    /// <summary>The part's view base +0x250 (ears and hair take the head's).</summary>
    int View(int part) => part is 0 or >= 14 ? HeadView : _view[part] >= 0 ? _view[part] : Frame(part);

    /// <summary>The overlay gallery image of <paramref name="item"/> on a part (item*16 + view base,
    /// BodyPartOverlay::SetOverlay @00418870) is in its file; else Sprite::SetBitmap @00489330 throws.</summary>
    public bool HasOverlayImage(int part, int item) => (uint)(item * 16 + View(part)) < (uint)_b.OverlayImages[part];

    /// <summary>BODY's r-value, BodyPartOverlay::GetOverlay(-1) @004188E0: the topmost item of layers 2, 1, 0; else -1.</summary>
    public int Worn(int part)
    {
        if (part < 0 || part >= BodySprites.Parts) return -1;
        for (int l = 2; l >= 0; l--) if (Overlay(part, l) != -1) return Overlay(part, l);
        return -1;
    }

    /// <summary>HAIR and WEAR's state (WorldFile v71, after the rest of the world).</summary>
    public bool Dressed => Hair != 0 || _clothes.Any(c => c != -1);
    public void WriteDress(BinaryWriter o) { o.Write(Hair); foreach (int c in _clothes) o.Write(c); }
    public void ReadDress(BinaryReader i) { Hair = i.ReadInt32(); for (int k = 0; k < _clothes.Length; k++) _clothes[k] = i.ReadInt32(); }

    public void WriteViews(BinaryWriter o)
    {
        for (int p = 1; p < 14; p++) { o.Write(_view[p]); o.Write(_frame[p]); o.Write(_flip[p]); o.Write(_slot0[p]); o.Write(_layers[p]); }
        o.Write(_plotDir); o.Write(_plotView);
    }

    public void ReadViews(BinaryReader i)
    {
        for (int p = 1; p < 14; p++)
            (_view[p], _frame[p], _flip[p], _slot0[p], _layers[p]) = (i.ReadInt32(), i.ReadInt32(), i.ReadBoolean(), i.ReadInt32(), i.ReadByte());
        (_plotDir, _plotView) = (i.ReadInt32(), i.ReadInt32());
        Layout();
    }

    // The direction and head view the part order was last made from.
    int _plotDir = 2, _plotView = 2;

    /// <summary>SkeletalCreature::UpdatePlotOrder @0042A900: the order is by the direction (+0x139A) and the head's view
    /// (+0x35C) as they are now, and held until the next call. UpdateSkeleton (only from SetCurrentPoseString) and
    /// ChangePhysicalPlane run it, so DIRN alone doesn't re-order the parts.</summary>
    public void Plot() => (_plotDir, _plotView) = (Dir, HeadView > 11 ? 0 : HeadView > 7 ? 1 : Dir);

    public void SetHeadImage()
    {
        int b = HeadMirror ? HeadViewFlat : HeadView;
        int i = Expression == 0 && Eyes == 1 ? b : b - 16 * Eyes + 16 + 32 * Expression;
        if (i < 0 || (HeadImageCount > 0 && i >= HeadImageCount)) return;
        HeadImage = i;
    }

    /// <summary>+0x139B: false = the left leg (chain 1) is down.</summary>
    public bool RightDown;
    public float DownX, DownY, UpX, UpY;
    /// <summary>The bounding box (Agent +0xBCC/+0xBD0, width +0xC60, height +0xC64).</summary>
    public float Left, Top, Right, Bottom;
    /// <summary>The 6 extreme points (+0x13CC): head press point, left foot, right foot, left hand, right hand, tail tip.</summary>
    public readonly (float x, float y)[] Points = new (float, float)[6];

    string _anim = "";
    int _cursor;
    /// <summary>+0x147C (Body.AnimHold, set before each step): a reached pose doesn't move the cursor on.</summary>
    public bool HoldCursor;
    /// <summary>+0x1398 (Body.HoldingHands, set before each step): holding hands with the pointer.</summary>
    public bool HoldingHands;
    readonly char[] _target = "XXXXXXXXXXXXXXX".ToCharArray();

    public Skeleton(SkeletonBody body, byte[][] poses, byte[][] gaits)
    {
        _b = body; _poses = poses; _gaits = gaits;
    }

    /// <summary>Parts o, p, q's (x0, y0) per frame (bytes 0..15 x, 16..31 y), copied when the skeleton is built
    /// (Limb::Limb / Limb::Reload copy the LimbData).</summary>
    public readonly byte[][] Ear = { new byte[32], new byte[32], new byte[32] };

    /// <summary>The GetLimbData @0042BBA0 reads of one build, on the process-wide static buffer <paramref name="buf"/>
    /// (@0060E098: x0, y0, x1, y1 × 16 frames, zero at start; written only when a part's att file exists, else returned
    /// as is). CreateBodyPart @0042E340 reads the head (its CreatureHead ctor @004211C0 reads parts 14, 15, 16) before
    /// the limbs 7..2, 9, 8, 11, 10, 13, 12; ReloadSkeleton @0042C110 the head (CreatureHead::Reload @004213B0) before
    /// the chains 2..13. DS has no o/p/q att files, so a creature's ears and hair take the last limb data read before
    /// it: zero for the first creature in a process, else part 12 (built) or 13 (reloaded) of the previous one.</summary>
    public void Built(byte[] buf, bool reload)
    {
        for (int e = 0; e < 3; e++)
        {
            if (_b.EarAtt[e] is { } att) Fill(buf, att);
            Array.Copy(buf, Ear[e], 32);
        }
        Fill(buf, _b.Att[reload ? 13 : 12]);
        Layout();
    }
    static void Fill(byte[] buf, int[][] att)
    {
        for (int f = 0; f < 16; f++) for (int i = 0; i < 4; i++) buf[16 * i + f] = (byte)att[f][i];
    }

    /// <summary>Each image's top-left (+8/+0xC), parts a..q (body = 1, ears/hair = 14..16), as
    /// UpdatePositionsWithRespectToDownFoot @00429AB0 sets them: the body at the rounded (down foot − leg − joint),
    /// each chain from the body's int position + its joint, a part at joint − its (x0, y0), the next joint + (x1 −
    /// x0, y1 − y0); then CreatureHead::UpdatePosn @004214F0 hangs parts o, p, q from the head's att points 2..4
    /// (frame = the head's, the ears take the head's notch).</summary>
    public readonly int[] ImgX = new int[BodySprites.Parts], ImgY = new int[BodySprites.Parts];

    /// <summary>CreatureHead::GetMouthMapPosition @00421600: the head image's top left + att point 1 (the head's att table at
    /// +0x30c / +0x34c) for the head's view base (+0x250), as floats of ints. CAOS MTHX / MTHY.</summary>
    public float MouthX => ImgX[0] + _b.Att[0][HeadView % 16][2];
    public float MouthY => ImgY[0] + _b.Att[0][HeadView % 16][3];

    /// <summary>SkeletalCreature::Visibility @0042DF60 (body, the six chains) and CreatureHead::Visibility @00422030
    /// (ears, hair): every image's rect (x, y, w, h); a part with no file has none.</summary>
    public IEnumerable<(int x, int y, int w, int h)> Images()
    {
        for (int p = 0; p < BodySprites.Parts; p++)
            if (_b.W[p] > 0) yield return (ImgX[p], ImgY[p], _b.W[p], _b.H[p]);
    }

    /// <summary>The keys of GeneratePlotOrder @0042A5A0 (table @005E2100): a row per direction for parts a..n; the last
    /// three (ears, hair) are read from the row of the head's view instead.</summary>
    static readonly int[][] PlotKeys =
    {
        new[] { 1, 0, -1, -2, -3, -1, -2, -3, -1, -2, -1, -2, 1, 2, 1, 1, 2 },
        new[] { 3, 0, -1, 0, 1, -1, 0, 1, -1, 1, -1, 1, -1, -2, -5, -5, -4 },
        new[] { 2, 0, -1, -2, -1, 1, 2, 3, -1, -2, 2, 3, -1, 0, -3, 3, 2 },
        new[] { 2, 0, 1, 2, 3, -1, -2, -1, 2, 3, -1, -2, -1, 0, 3, -3, 2 },
    };

    /// <summary>The image to draw per part with a file, back to front (ties keep part order). Frames: the body adds
    /// 16 × pregnancy stage (Body::SetViewAndImage @00423380); ears = the head's view + 16 × ear state, hair = the flat
    /// view + 16 × hair state (SetHeadImage @00421A70). The head's view for the ear and hair keys (+0x35C,
    /// CreatureHead::UpdatePosn @004214F0) is 0 for views above 11, 1 above 7, else the direction. Facing left (Dir 3)
    /// with the mirror flag, every part but 8..11, 14, 15 draws its right-facing (+0x254) frame flipped
    /// (BodyPart::SetViewAndImage @00422DD0); a head wearing anything is not flipped (@00421CAA). Clothes
    /// (BodyPartOverlay::UpdateOverlay @00418920) are yielded as more images of the same part, at its place and with its
    /// flip (a flipped sprite mirrors all layers, Sprite::Draw @00489160): layer 0 replaces the part's image (not on ears
    /// and hair, whose image is set afterwards, nor on a pregnant body), layers 1..3 go on top.</summary>
    public IEnumerable<(int part, string stem, int frame, int x, int y, bool flip)> Drawn(int pregnancy)
    {
        bool left = HeadMirror && Dir == 3;
        bool headWears = Enumerable.Range(0, 4).Any(l => Overlay(0, l) != -1);
        foreach (int p in Enumerable.Range(0, BodySprites.Parts).OrderBy(p => PlotKeys[p < 14 ? _plotDir : _plotView][p]))
        {
            if (_b.W[p] <= 0) continue;
            bool held = p is >= 1 and < 14 && _view[p] >= 0;
            bool flip = held ? _flip[p] : left && p is not (8 or 9 or 10 or 11 or 14 or 15) && !(p == 0 && headWears);
            int Part() => flip && Notch[p] <= 3 ? Notch[p] : Frame(p);
            int frame = p switch
            {
                0 => HeadImage,
                14 or 15 => HeadView + 16 * HeadEarState,
                // DS's hair files have 16 frames, so DS throws for a ruffled one; ours draws state 0
                16 => HeadViewFlat + 16 * Hair < _b.Images[16] ? HeadViewFlat + 16 * Hair : HeadViewFlat,
                _ => (held ? _frame[p] : Part()) + (p == 1 ? 16 * pregnancy : 0),
            };
            // layer 0: an overlay image in place of the part's own
            int over = p >= 14 || (p == 1 && pregnancy > 0) ? -1
                     : held ? _slot0[p]
                     : Overlay(p, 0) != -1 ? Overlay(p, 0) * 16 + View(p) : -1;
            if ((uint)over < (uint)_b.OverlayImages[p]) yield return (p, _b.OverlayStem[p], over, ImgX[p], ImgY[p], flip);
            else yield return (p, _b.Stem[p], frame, ImgX[p], ImgY[p], flip);
            for (int l = 1; l < 4; l++)
                if ((!held || (_layers[p] & 1 << l) != 0) && Overlay(p, l) is var item && item != -1 && HasOverlayImage(p, item))
                    yield return (p, _b.OverlayStem[p], item * 16 + View(p), ImgX[p], ImgY[p], flip);
        }
    }

    /// <summary>SkeletalCreature::ClickAction @00427AB0 below its CLAC 13/14 test: above the head image's (+0x135C, part
    /// a) vertical centre → 0; in part c's image (+0x1360) → 2, else in part f's (+0x1364) → 2 (all edges in); else
    /// 0x7fffffff.</summary>
    public int ClickAction(float x, float y)
    {
        if (y < ((double)ImgY[0] + (_b.H[0] + ImgY[0])) * 0.5) return 0;
        foreach (int p in new[] { 2, 5 })
            if (ImgY[p] <= y && y <= _b.H[p] + ImgY[p] && ImgX[p] <= x && x <= _b.W[p] + ImgX[p]) return 2;
        return int.MaxValue;
    }

    /// <summary>Stand with the down foot at (x, y); the start notches are the pose's digits.</summary>
    public void Place(float x, float y, int pose) => Place(x, y, PoseString(pose));

    /// <summary>As <see cref="Place(float, float, int)"/> with a pose string (15 characters).</summary>
    public void Place(float x, float y, string pose)
    {
        for (int i = 0; i < 15; i++) _target[i] = pose[i];
        for (int i = 0; i < 14; i++) if (char.IsDigit(_target[i + 1])) Notch[i] = _target[i + 1] - '0';
        if (_target[0] >= '0' && _target[0] <= '3') Dir = PoseDir = _target[0] - '0';
        DownX = x; DownY = y;
        HeadPoseString();
        Layout();
        Commit();                                                    // MoveFootTo ends with CommitPositions
    }

    /// <summary>CommitPositions @0042F470: the up foot (+0x13B0) and top (+0x13B8) the next foot test
    /// sweeps from.</summary>
    public float PrevUpX, PrevUpY, PrevTop;
    public void Commit() { PrevUpX = UpX; PrevUpY = UpY; PrevTop = Top; }

    /// <summary>UpdateFeet @0042A1F0 on a DS map (Map::TestNewUpFootInRoomSystem): a wall pushes the
    /// feet back, the feet snap to the floors around the down foot, the slope loci are set. Then the
    /// skeleton is laid out again and committed. <paramref name="perm"/> is the creature's (+0xC08).</summary>
    public FootResult Feet(WorldMap map, int perm)
    {
        var f = map.TestNewUpFoot(DownX, DownY, PrevUpX, PrevUpY, UpX, UpY, Left, Right, PrevTop, Top, perm, Dir == 2);
        DownX = f.DownX; DownY = f.DownY;
        if (f.Swap) RightDown = !RightDown;
        if (f.Blocked || f.Swap || f.Fall) Layout();
        Commit();
        return f;
    }

    /// <summary>UpdateFeet @0042A1F0 in a vehicle (movement status 3): Map::TestNewUpFootInRectangle @00513FC0 (disasm)
    /// against the cabin <paramref name="l"/>..<paramref name="b"/>. The up foot is held 0.1 px inside the sides (the
    /// left test first: the body's left edge, then the right) and below the bottom less 0.1 it becomes the down foot;
    /// otherwise the down foot shifts by the side push. No fall, no slope loci. Laid out again after a hit or a swap, then
    /// committed. Gives the hit and its side (WALL, event 7).</summary>
    public (bool Hit, int Side) FeetInRect(float l, float r, float t, float b)
    {
        const double tenth = 0.1f;
        double ux = UpX, uy = UpY, dx = DownX;
        double lo = dx < ux ? dx : ux, hi = dx < ux ? ux : dx;
        double newX = ux;
        bool hit = false;
        int side = 0;
        double a = (lo - Left) + l + tenth;
        if (!(a <= ux)) { hit = true; newX = a; }
        else
        {
            double rb = r - (double)(float)(Right - hi) - tenth;
            if (rb < ux) { hit = true; side = 1; newX = rb; }
        }
        double c = b - tenth;
        bool swap = c < uy;
        if (swap) { DownX = (float)newX; DownY = (float)c; RightDown = !RightDown; }
        else DownX = (float)(newX - ux + dx);
        if (hit || swap) Layout();
        Commit();
        return (hit, side);
    }

    /// <summary>The 15-character pose string from the creature's 256-slot table.</summary>
    public string PoseString(int n) => Encoding.ASCII.GetString(_poses[n & 255], 0, 15);

    void SetTarget(int pose)
    {
        string s = PoseString(pose);
        for (int i = 0; i < 15; i++) _target[i] = s[i];
    }

    /// <summary>SetAnimationString @0042B310: stored only if it differs; the first pose becomes the target.</summary>
    /// <summary>The target pose string (+0x1394..), for traces.</summary>
    public string Target => new(_target);
    public void SetAnimation(string anim)
    {
        if (anim == _anim) return;
        _anim = anim; _cursor = 0;
        if (anim.Length >= 3 && char.IsDigit(anim[0])) SetTarget(int.Parse(anim.Substring(0, 3)));
    }

    /// <summary>SkeletalCreature::AnimOver @0042B520 (CAOS OVER): the animation pointer (+0x1478) is at
    /// the string's end; always with a POSE (no animation), never with an 'R' one.</summary>
    public bool AnimOver => _cursor >= _anim.Length;

    /// <summary>POSE (ShowPose @0042B560): one pose, no animation.</summary>
    public void ShowPose(int pose) { _anim = ""; _cursor = 0; SetTarget(pose); }

    /// <summary>SkeletalCreature::SetTargetPoseString @0042AF30: the same string as the target (strcmp) returns
    /// HasTargetPoseStringBeenReached (vtable +0x184); else the string is copied in and it returns false.</summary>
    public bool SetTargetPose(string pose)
    {
        if (pose == Target) return Reached();
        for (int i = 0; i < 15; i++) _target[i] = pose[i];
        return false;
    }
    /// <summary>SkeletalCreature::ResetAnimationString @0042F650: the animation string (+0x141C) emptied and its
    /// pointer (+0x1478) back to the start; the target pose stays, so the pose steps go on towards it and hold.</summary>
    public void ResetAnimation() { _anim = ""; _cursor = 0; }

    /// <summary>The gait's animation string (16 gaits of up to 8 poses, the gait genes).</summary>
    public string Gait(int g) => Encoding.ASCII.GetString(_gaits[g]).Split('\0')[0];

    /// <summary>SkeletalCreature::Walk @0042D0D0: the gait whose locus (+0x2A54) is highest and above 0,
    /// among the non-empty gaits; gait 0 when none is.</summary>
    public static int ChooseGait(Anima.C2E.Life.Locus[] loci, byte[][] gaits)
    {
        int best = 0; float v = 0f;
        for (int k = 0; k < 16; k++)
            if (gaits[k][0] != 0 && v < loci[k].Value) { v = loci[k].Value; best = k; }
        return best;
    }

    /// <summary>
    /// One pose step (SkeletalCreature::Update @0042AFF0, every second tick): every part steps one notch
    /// towards the target (MoveTowardsTargetPoseString @0042ABC0), then, if the target is reached, the
    /// animation moves to its next pose (R repeats from the start). Then the skeleton is laid out from
    /// the down foot (UpdateSkeleton @0042AA80). A change of direction goes one step at a time through
    /// the turn table (005E2268), which also sets the head for that step.
    /// </summary>
    public float Step()
    {
        float muscle = 0f;   // MuscleEnergyUsed (+0x2A48): 1/256 (float @005ACC04) per notch step, before the head override
        // holding hands with the pointer (+0x1398), the target's front arm is written to notches 1, 2 (humerus,
        // radius) by the current direction: 2 → the right arm (+0x1417), 3 → the left (+0x1415); it stays in the target
        if (HoldingHands && Dir == 2) { _target[11] = '1'; _target[12] = '2'; }
        else if (HoldingHands && Dir == 3) { _target[9] = '1'; _target[10] = '2'; }
        char d = _target[0], head = _target[1];
        // '?' faces "it", '!' faces away (MoveTowardsTargetPoseString @0042ABC0): by the sign of TrackIt x
        // (+0xD00, even when stale) minus the down foot x, 0 counting as right; introspective: no turn
        bool fromQ = d == '?';
        if (d == '?' || d == '!')
            d = Introspective ? 'X' : (TrackX - DownX >= 0f) == fromQ ? '2' : '3';
        if (d >= '0' && d <= '3' && d - '0' != PoseDir)
        {
            // row by the current direction (2: 0, 3: 2, else 4), +1 with the head at 4/5; facing away
            // with the head at 4 turns as if to 2
            int row = Dir == 2 ? 0 : Dir == 3 ? 2 : 4;
            if (Notch[0] > 3) { row++; if (Notch[0] == 4 && Dir == 0) d = '2'; }
            int e = (d - '0' + row * 4) * 2;
            d = TurnTable[e]; head = TurnTable[e + 1];
            if (fromQ && It is not null && ItBehind)              // from '?', "it" behind: away, not front
            {
                if (d == '1') d = '0';
                if (head == '4') head = '5';
            }
        }
        if (d >= '0' && d <= '3') Dir = PoseDir = d - '0';
        // every part but 'X' steps one notch towards its target char (a char compare: any char, not only digits);
        // then the head (new string char 1) jumps to a target char ≥ '4', or leaves a current ≥ 4 through 1
        if (head == '?') head = (char)('0' + HeadLook());
        for (int i = 0; i < 14; i++)
        {
            char ch = i == 0 ? head : _target[i + 1];
            if (ch == 'X') continue;
            int g = ch - '0', was = Notch[i];
            if (i == 0 && ch >= '4') Notch[0] = g;                     // the head jumps to 4/5 ...
            else if (i == 0 && was >= 4) Notch[0] = 1;                 // ... and leaves them through 1
            else Notch[i] += Math.Sign(g - was);
            if (g != was) muscle += 1f / 256f;
        }
        HeadPoseString();                                              // the new string through SetCurrentPoseString
        // SkeletalCreature::Update @0042AFF0: only while the animation pointer (+0x1478) is not at the string's end
        if (_cursor < _anim.Length && Reached())
        {
            if (!HoldCursor) _cursor += 3;                           // +0x147C: holding hands, the mouse near the down foot
            if (_cursor < _anim.Length && _anim[_cursor] == 'R') _cursor = 0;
            if (_cursor + 3 <= _anim.Length && char.IsDigit(_anim[_cursor])) SetTarget(int.Parse(_anim.Substring(_cursor, 3)));
        }
        Layout();
        return muscle;
    }

    /// <summary>HasTargetPoseStringBeenReached @0042AFB0: every digit ('0'-'9') of the target (+0x140C, 15 chars)
    /// equals the current pose string's char (+0x13FC: the direction, then the notches).</summary>
    public bool Reached()
    {
        if (_target[0] >= '0' && _target[0] <= '9' && PoseDir != _target[0] - '0') return false;   // mid-turn
        for (int i = 0; i < 14; i++)
        {
            char ch = _target[i + 1];
            if (ch >= '0' && ch <= '9' && Notch[i] != ch - '0') return false;
        }
        return true;                                                  // '?', '!' and 'X' are never waited for
    }

    /// <summary>The point the creature attends to ("it", +0xD00/+0xD04, Creature::TrackIt @00418BD0, every 4th
    /// tick): IT's WhereShouldCreaturesPressMe, the bottom centre of its box (a creature: head point). null = no it.</summary>
    public (float x, float y)? It;
    /// <summary>TrackIt's x (+0xD00) and the introspective flag (+0xCFC), for the direction codes '?' and '!';
    /// the world sets them each tick, and <see cref="It"/> / <see cref="ItBehind"/> for the head's '?'.</summary>
    public float TrackX;
    public bool Introspective;
    /// <summary>Plane of "it" is behind the creature's (head '?' within 16 px gives 5, not 4).</summary>
    public bool ItBehind;

    /// <summary>Turn table @005E2268 (MoveTowardsTargetPoseString): 6 rows x 4 target directions, each the
    /// direction and head notch for this step. Right to left goes 2/4, 1/4, 3/1.</summary>
    static readonly string TurnTable = "252421240514211435343431051414310514213105142131";

    static readonly string LookTable ="3333333233223222222212220122011200110011";   // Look @005E2240, 10 rows x 4

    /// <summary>The head's '?' in MoveTowardsTargetPoseString @0042ABC0: no it gives 1; it within 16 px
    /// across gives 4 (5 if behind); otherwise the Look table, column |dx| / 32 (beyond 3: 1), row
    /// (it y - body y) / 8 + 5 clamped 0..9. Rounding is the x87 default (to nearest even).</summary>
    public int HeadLook()
    {
        if (It is not { } it) return 1;
        int adx = (int)MathF.Round(MathF.Abs(it.x - DownX), MidpointRounding.ToEven);
        if (adx < 16) return ItBehind ? 5 : 4;
        int col = adx >> 5;
        if (col >= 4) return 1;
        // x87: FILD body y, FSUBR TrackIt y, × 0.125, + 5 (exact in double), one FSTP to float, FISTP to even
        int row = (int)MathF.Round((float)(((double)it.y - BodyTop) * 0.125 + 5.0), MidpointRounding.ToEven);
        row = Math.Clamp(row, 0, 9);
        return LookTable[row * 4 + col] - '0';
    }

    /// <summary>The head part's centre: its int position (+0x135C → +8/+0xC) + half its size (+0x200/+0x204),
    /// the point SkeletalCreature::Update @0042AFF0 looks up the head's room type at (water 8/9 = no air).</summary>
    public (float x, float y) HeadCentre;

    /// <summary>The body sprite's top (the body entity's y, +0x1358 → +0xC); set by Layout.</summary>
    public float BodyTop;

    /// <summary>BodyPart frame (bodydraw @00422E00): direction base + notch; notch 4/5 (head facing out or
    /// in) is frame 12 for direction 0 or for 2/3 with notch 5, else 8.</summary>
    int Frame(int part) => Notch[part] <= 3 ? DirBase[Dir] + Notch[part]
                         : Dir == 0 || (Dir >= 2 && Notch[part] == 5) ? 12 : 8;
    /// <summary>Attachment points by the part's held view +0x250 (UpdateSkeleton @0042AA80), not by the direction: they
    /// too keep the old view after DIRN until a pose step.</summary>
    int[] Att(int part) => _b.Att[part][View(part) % 16];

    (int x, int y) ChainSum(int chain)
    {
        int x = 0, y = 0;
        foreach (int p in Chains[chain]) { var a = Att(p); if (p == 0) continue; x += a[2] - a[0]; y += a[3] - a[1]; }
        return (x, y);
    }

    /// <summary>
    /// UpdatePositionsWithRespectToDownFoot @00429AB0: from the down foot, back up its leg to the body
    /// joint, then out along each chain to its end; the head's press point is its x centre, top + h/6.
    /// The box spans the 6 points, widened to the head's middle two thirds.
    /// </summary>
    public void Layout()
    {
        var B = Att(1);
        int down = RightDown ? 2 : 1, up = RightDown ? 1 : 2;
        var sd = ChainSum(down);
        // Float rounding as in the disasm (double is exact for these float + small-int sums, like x87's
        // extended): fx/fy are stored floats; the body's y rounds once from DownY − sum − joint.
        float fx = DownX - sd.x, fy = DownY - sd.y;                 // the down leg's joint on the body
        BodyTop = MathF.Round((float)((double)DownY - sd.y - B[2 * down + 1]), MidpointRounding.ToEven);   // the body entity's int y
        // a chain's end: x stays on the x87 stack ((fx − dx) + sum, one rounding), y is stored after fy − dy
        (float, float) End(int chain)
        {
            var s = ChainSum(chain);
            return ((float)((double)fx - (B[2 * down] - B[2 * chain]) + s.x), fy - (B[2 * down + 1] - B[2 * chain + 1]) + s.y);
        }
        (UpX, UpY) = End(up);
        var neck = Att(0);
        float by = fy - (B[2 * down + 1] - B[1]);                   // the head joint, stored
        float hx = fx - (B[2 * down] - B[0]) - neck[0], hy = by - neck[1];
        // The head entity's size (+0x200/+0x204) is that of the bitmap showing: a worn layer-0 item's image
        // (EntityImage::SetOverlayIndex @00577430), smaller than the bare head's.
        bool clothed = Overlay(0, 0) != -1 && HasOverlayImage(0, Overlay(0, 0));
        float w = clothed ? _b.OverlayHeadW : _b.HeadW, h = clothed ? _b.OverlayHeadH : _b.HeadH;
        // press point y: (by − neck y) + H·(1/6f) on the stack, one rounding
        Points[0] = (w * 0.5f + hx, (float)((double)by - neck[1] + (double)h * (1f / 6f)));
        HeadCentre = (MathF.Round(hx, MidpointRounding.ToEven) + w * 0.5f, MathF.Round(hy, MidpointRounding.ToEven) + h * 0.5f);
        Points[down] = (DownX, DownY);
        Points[up] = (UpX, UpY);
        Points[3] = End(3); Points[4] = End(4); Points[5] = End(5);
        float l = float.MaxValue, r = -float.MaxValue, t = float.MaxValue, bo = -float.MaxValue;
        foreach (var (x, y) in Points) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); bo = Math.Max(bo, y); }
        l = Math.Min(l, hx + w * (1f / 6f));
        r = Math.Max(r, (float)((double)hx + w - w * (1f / 6f)));   // (hx + W) unrounded − float(W/6)
        Left = l; Right = r; Top = t; Bottom = bo;
        // the images: body at its rounded position, then each chain from the body's int position
        int bx = (int)MathF.Round((float)((double)DownX - sd.x - B[2 * down]), MidpointRounding.ToEven), byi = (int)BodyTop;
        ImgX[1] = bx; ImgY[1] = byi;
        for (int c = 0; c < 6; c++)
        {
            int jx = bx + B[2 * c], jy = byi + B[2 * c + 1];
            foreach (int p in Chains[c])
            {
                var a = Att(p);
                ImgX[p] = jx - a[0]; ImgY[p] = jy - a[1];
                if (p != 0) { jx += a[2] - a[0]; jy += a[3] - a[1]; }
            }
        }
        int f = Frame(0) % 16;
        for (int e = 0; e < 3; e++)
        {
            ImgX[14 + e] = ImgX[0] + neck[4 + 2 * e] - Ear[e][f];
            ImgY[14 + e] = ImgY[0] + neck[5 + 2 * e] - Ear[e][16 + f];
        }
    }

    /// <summary>
    /// UpdateFeet @0042A1F0 on a flat floor at <paramref name="floorY"/> (Map::SnapFeetToFloor
    /// @00513B20, SnapPointsToFloor @00513910): each foot snaps to a floor at most 50 px below it, at
    /// floor − 0.1; the foot with the smaller gap to its floor is planted, the current one on a tie. A
    /// swap re-lays the skeleton from the new down foot. Returns true on a swap (a step).
    /// </summary>
    public bool Feet(float floorY) => Feet(_ => floorY);

    /// <summary>As <see cref="Feet(float)"/> with the floor's y at each x (a sloped floor).</summary>
    public bool Feet(Func<float, float> floorAt)
    {
        float fd = floorAt(DownX), fu = floorAt(UpX);
        bool swap = fu - UpY < fd - DownY;
        if (swap)
        {
            RightDown = !RightDown;
            DownX = UpX;
            fd = fu;
        }
        if (swap || DownY != fd - 0.1f) { DownY = fd - 0.1f; Layout(); }
        return swap;
    }

    /// <summary>The state a save needs (the rest follows from <see cref="Layout"/>).</summary>
    public void Write(BinaryWriter o)
    {
        o.Write(Dir); o.Write(PoseDir); foreach (int n in Notch) o.Write(n);
        o.Write(RightDown); o.Write(DownX); o.Write(DownY);
        o.Write(_anim); o.Write(_cursor); o.Write(new string(_target));
        o.Write(PrevUpX); o.Write(PrevUpY); o.Write(PrevTop);
        foreach (var e in Ear) o.Write(e);
        o.Write(HeadMirror); o.Write(HeadView); o.Write(HeadViewFlat); o.Write(HeadImage); o.Write(HeadImageCount);   // v47
        o.Write(HeadStem);                                                                                               // v48
    }

    public void Read(BinaryReader i)
    {
        Dir = i.ReadInt32(); PoseDir = i.ReadInt32(); for (int k = 0; k < 14; k++) Notch[k] = i.ReadInt32();
        RightDown = i.ReadBoolean(); DownX = i.ReadSingle(); DownY = i.ReadSingle();
        _anim = i.ReadString(); _cursor = i.ReadInt32(); i.ReadString().CopyTo(0, _target, 0, 15);
        Layout();
        PrevUpX = i.ReadSingle(); PrevUpY = i.ReadSingle(); PrevTop = i.ReadSingle();
        foreach (var e in Ear) i.Read(e, 0, 32);
        HeadMirror = i.ReadBoolean(); HeadView = i.ReadInt32(); HeadViewFlat = i.ReadInt32(); HeadImage = i.ReadInt32(); HeadImageCount = i.ReadInt32();
        HeadStem = i.ReadString();
        Plot();                                                        // saves before v77 don't hold the order
        Layout();
    }

    /// <summary>The body from a C2E save (SkeletalCreature::Read; SaveExport "skeletal"): direction
    /// +0x139A, down leg +0x139B, feet, the current and target pose strings (+0x13FC: direction char, then the
    /// notches), the animation buffer and read position, the committed up foot and top (CommitPositions).</summary>
    public void Restore(int dir, bool rightDown, (float x, float y) down, string current, string target,
                        string anim, int cursor, (float x, float y) committedUp, float committedTop)
    {
        Dir = dir; RightDown = rightDown; DownX = down.x; DownY = down.y;
        if (current.Length > 0 && current[0] >= '0' && current[0] <= '3') PoseDir = current[0] - '0';
        for (int i = 0; i < 14 && i + 1 < current.Length; i++) if (char.IsDigit(current[i + 1])) Notch[i] = current[i + 1] - '0';
        for (int i = 0; i < 15; i++) _target[i] = i < target.Length && target[i] != '\0' ? target[i] : 'X';
        _anim = anim; _cursor = Math.Clamp(cursor, 0, anim.Length);
        Layout();
        PrevUpX = committedUp.x; PrevUpY = committedUp.y; PrevTop = committedTop;
    }

    /// <summary>What a save keeps of the animation and the target pose (for the C2E save writer).</summary>
    public (string Anim, int Cursor, string Target) Saved => (_anim, _cursor, new string(_target));

    /// <summary>Skip a saved skeleton.</summary>
    public static void Skip(BinaryReader i) { i.ReadBytes(4 + 4 + 14 * 4 + 1 + 8); i.ReadString(); i.ReadInt32(); i.ReadString(); i.ReadBytes(12 + 3 * 32 + 1 + 16); }

    /// <summary>Shift the whole skeleton by dx (a wall push, Map::IsRegionBlockedByVerticalWall).</summary>
    public void Shift(float dx) { DownX += dx; Layout(); }

    /// <summary>SkeletalCreature::MoveFootTo @00428C40 (CAOS MVFT): the pose stays; laid out first with the left
    /// foot down at the origin (DAT_0060e0f0, taken as (0, 0)), the right foot is the down one if it hangs more
    /// than 4 px lower; then the down foot goes to (x, y) and the positions are committed. +0xC10 = 0 (it falls) is set by the caller (MVFT).</summary>
    public void MoveFootTo(float x, float y)
    {
        RightDown = false; DownX = 0; DownY = 0;
        Layout();
        if (Points[2].y > 4f) RightDown = true;
        DownX = x; DownY = y;
        Layout();
        Commit();
    }

    /// <summary>A move of the whole creature by (dx, dy) (MVTO/MVSF on a creature: the down foot moves with it).</summary>
    public void MoveBy(float dx, float dy) { DownX += dx; DownY += dy; Layout(); Commit(); }

    /// <summary>SkeletalCreature::MoveTo @00428B00 (the carried creature's move, HandleMovementWhenCarried / StartCarrying):
    /// the left foot down at (0, 0) (@0060E0F0, a static zero), layout; the right foot goes down if it is lower (+0x13E0
    /// &gt; 0); the down foot then moves by (x, y) − the box's top left, layout, commit. (Up foot and +0x13B8 are set to
    /// -9876 first; the layout and commit overwrite them.) +0xC10 = 0 is the caller's.</summary>
    public void MoveTo(float x, float y)
    {
        RightDown = false; DownX = 0f; DownY = 0f;
        Layout();
        if (Points[2].y > 0f) { RightDown = true; (DownX, DownY) = Points[2]; }
        DownX = (x - Left) + DownX;
        DownY = (y - Top) + DownY;
        Layout();
        Commit();
    }

    /// <summary>SkeletalCreature::MoveToSafePlace @00428A20 (MVSF on a creature): the down foot to (x, y), i.e. the
    /// skeleton moved by (x, y) − down foot. DS passes the moved right foot (+0x13DC, Points[2]) as <b>both</b> feet
    /// to Map::FindSafeCreatureLocation @0050F950 with the moved top (+0x13C4), and the place found becomes the down
    /// foot (a left-down creature thus shifts by its foot spread). The search, in 5 px steps (@005AE664), tests
    /// IsCreatureLocationValidInRoomSystem: 100 steps up at x; then for 100 columns x ∓ 5k (left, then right) 100
    /// steps up; then the same downwards. False (no move) when nothing is valid. +0xC10 = 0 (it falls) is set by the caller (MVSF).</summary>
    public bool MoveToSafePlace(WorldMap map, int perm, float x, float y)
    {
        // x87 (disasm): dy is stored as a float, x − down x stays on the stack unrounded until + the right foot's x
        float dy = y - DownY;
        float fx = (float)((double)x - DownX + Points[2].x), fy = dy + Points[2].y, top = dy + Top;
        if (!FindSafeCreatureLocation(map, fx, fy, fx, fy, top, false, perm, out float nx, out float ny)) return false;
        DownX = nx; DownY = ny;
        Layout();                                                    // UpdatePositionsWithRespectToDownFoot
        Commit();
        return true;
    }

    /// <summary>SkeletalCreature::MoveToSafePlaceGivenCurrentLocation @00428990 (TryToBeDropped's safe place): the search
    /// from its own feet (+0x13D4, +0x13DC), top (+0x13C4) and down leg (+0x139B); the place found becomes the down foot,
    /// layout, commit (+0xC10 = 0 is the caller's). The body check (+0x1358) is the caller's (no skeleton, nothing).</summary>
    public bool MoveToSafePlaceGivenCurrentLocation(WorldMap map, int perm)
    {
        if (!FindSafeCreatureLocation(map, Points[1].x, Points[1].y, Points[2].x, Points[2].y, Top, RightDown, perm,
                                      out float nx, out float ny)) return false;
        DownX = nx; DownY = ny;
        Layout();
        Commit();
        return true;
    }

    /// <summary>Map::FindSafeCreatureLocation @0050F950: both feet and the top move together in 5 px steps (@005AE664,
    /// float sums), each tested with IsCreatureLocationValidInRoomSystem: 100 steps up in place; then for 100 columns
    /// ∓ 5k px (left, then right; each column starts from the given heights) 100 steps up; then the same downwards. The
    /// result is the left foot when <paramref name="right"/> is false (+0x139B = 0), else the right foot.</summary>
    public static bool FindSafeCreatureLocation(WorldMap map, float lx, float ly, float rx, float ry, float top, bool right,
                                                int perm, out float ox, out float oy)
    {
        bool Try(float cl, float cr, float sign, out float ox, out float oy)
        {
            float pl = ly, pr = ry, pt = top;
            for (int i = 0; i < 100; i++)
            {
                pl += sign * 5f; pr += sign * 5f; pt += sign * 5f;
                if (map.IsCreatureLocationValid(cl, pl, cr, pr, pt, perm)) { (ox, oy) = right ? (cr, pr) : (cl, pl); return true; }
            }
            ox = oy = 0; return false;
        }
        bool Search(float sign, out float ox, out float oy)
        {
            if (Try(lx, rx, sign, out ox, out oy)) return true;
            float ll = lx - 5f, rl = rx - 5f, lr = lx + 5f, rr = rx + 5f;
            for (int k = 0; k < 100; k++, ll -= 5f, rl -= 5f, lr += 5f, rr += 5f)
                if (Try(ll, rl, sign, out ox, out oy) || Try(lr, rr, sign, out ox, out oy)) return true;
            return false;
        }
        return Search(-1f, out ox, out oy) || Search(1f, out ox, out oy);
    }
}
