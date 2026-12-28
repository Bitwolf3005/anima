
namespace Anima.C2E.Presentation;

public sealed class ImagePart(string sprite, int first, int count, double relX = 0, double relY = 0)
{
    /// <summary>The gallery (CAOS name) and the first image (EntityImage +0x1C, ABBA); GALL changes both (<see cref="SetGallery"/>).</summary>
    public string Sprite { get; private set; } = sprite;
    public int First { get; private set; } = first;
    public int Count { get; private set; } = count;
    /// <summary>The count the part was made with: <see cref="Count"/> until TINT replaces it, and what DS sizes a simple
    /// agent's handle and pick-up point lists by.</summary>
    public int CountMade { get; internal set; } = count;
    /// <summary>The part's position relative to the agent; PAT: MOVE (CompoundAgent::MovePart @004A6660) changes it.</summary>
    public double RelX = relX, RelY = relY;
    /// <summary>A UIGraph's (PAT: GRPH @0045A560; part flag +0x1C bit 0x10) lines; null for any other part. Display only.</summary>
    public GraphPart? Graph;
    /// <summary>When the part was made. Within one plane the engine draws in this order (DrawableObjectHandler::
    /// InsertObject @0047D980's list is appended to), not by part number. Not saved: a load makes them in number order.</summary>
    public readonly long Made = Interlocked.Increment(ref _made);
    static long _made;
    public int Base;
    /// <summary>PAT: plane, relative to the agent's (display only: the page draws parts in plane order).</summary>
    public int Plane;
    /// <summary>PAT: BUTT: the message a click sends the agent; -1 for any other part.</summary>
    public int ButtonMessage = -1;
    /// <summary>PAT: BUTT option != 0: the hand hits only its solid pixels (UIButton +0x28, IsOver @004B4CD0; also the
    /// part's +4 flag that CompoundAgent::HitTest @004A5700 reads). Otherwise its image's rectangle, edges included.</summary>
    public bool ButtonPixel;
    /// <summary>CompoundPart+4, pixel-perfect hit testing (default on; TRAN, CompoundAgent::SetPixelPerfectTesting @004A6040;
    /// PAT: BUTT sets it to its option): CompoundAgent::HitTest @004A5700 tests solid pixels, else the rectangle.</summary>
    public bool PixelPerfect = true;
    /// <summary>A CameraPart's RemoteCamera (CameraPart::GetCamera; part flag +0x1C bit 0x20, which SCAM tests); null for
    /// any other part. PAT: CMRA doesn't make one yet.</summary>
    public MainCamera? Camera;
    /// <summary>A UITextPart's saved state (part flag +0x1C bit 4; FRMT, PTXT, NPGS, PAGE); null for any other part.</summary>
    public TextPart? Text;
    /// <summary>SHOW 0: EntityImage +0x1EC clear (Unlink @00577030, off the main camera's draw list); saved, and
    /// EntityImage::Read @00577810 re-applies it. Display only: VISI, clicks and creatures don't look at it.</summary>
    public bool Hidden;
    /// <summary>A UIButton's (PAT: BUTT) hover animation (+0x40, copied by the ctor @004B4BF0; saved); null for any other
    /// part. While the pointer is over the button, <see cref="Pointer.ButtonTick"/> plays it (Tick @004B4D70).</summary>
    public byte[]? HoverAnim;
    /// <summary>A UIButton's own animation (+0x30): UIButton::SetAnim @004B51A0 keeps a copy of each ANIM that
    /// CompoundPart::SetAnim accepted, restored when the pointer leaves. Empty until the first ANIM; saved.</summary>
    public byte[] ButtonAnim = [];
    /// <summary>UIButton +0x4C: the hover animation is playing. Not saved (UIButton::Write skips it, so 0 after a load).</summary>
    public bool Hovering;
    /// <summary>The image shown, counted from <see cref="First"/> (POSE n sets Base + n).</summary>
    public int Image;
    /// <summary>Drawn flipped left to right (CompoundPart::DrawMirrored @004A71A0, MIRA). Display only.</summary>
    public bool Mirrored;
    /// <summary>ALPH: EntityImage +0x244 (on) and +0x248 (saved, and re-applied by EntityImage::Read). The sprite draws
    /// each channel as src + ((dst - src) * alpha &gt;&gt; 8), so 0 = opaque and 256 = unseen; a mirrored sprite draws
    /// opaque (Sprite::Draw @00489160 tests that first). Null = never set here: a save keeps the loaded value.</summary>
    public bool AlphaOn;
    public int? Alpha;
    /// <summary>Red, green, blue, rotation, swap of a ClonedEntityImage (TINT, TINO, a text part), 128 = as the file;
    /// null while the image is the shared gallery's. The pixels are presentation; the clone also changes GALL.</summary>
    public short[]? Tint;
    public static short[] NeutralTint => [128, 128, 128, 128, 128];
    /// <summary>LINE: the lines drawn on this image (display only, not saved); null while there are none.</summary>
    public List<DrawnLine>? Lines;
    /// <summary>A ClonedEntityImage loaded from a C2E save: its own recoloured bitmaps (16-bit, 565 if
    /// <see cref="CloneRgb565"/>), indexed by First + Image (First counts from 0). The save holds no tint values; TINT
    /// and GALL drop them. Null for any other image.</summary>
    public (int W, int H, byte[] Pixels)[]? Cloned;
    public bool CloneRgb565 = true;
    /// <summary>A loaded clone's source first image (clone_base): a re-TINT reads the file from First + this; GALL
    /// makes it 0.</summary>
    public int CloneBase;
    readonly byte[] anim = new byte[100];
    int length, index, rate = 1, counter;

    public int Pose => Image - Base;
    public bool AnimOver => length == 0;

    /// <summary>SetAnim @00577B90: 1..100 frames not starting with 255 are copied and run from the first; anything else
    /// (empty, over 100, a leading 255) only ends the running one (+0x1DC = 0, the index kept). Counter and pose untouched.</summary>
    public void SetAnim(byte[] frames)
    {
        int n = frames.Length;
        if (n == 0 || n > 100 || frames[0] == 255) { length = 0; return; }
        Array.Copy(frames, anim, n);
        length = n;
        index = 0;
    }

    /// <summary>EntityImage::ValidatePose @00578200 (unsigned compares on absolute indices: First + Base = +0x18,
    /// First = +0x1C, Count = +0x44): the frame Base + n lies inside the NEW: count and inside the sprite file.</summary>
    public bool ValidatePose(int n, int bitmaps) =>
        n >= 0 && (uint)(First + Base + n) < (uint)(Count + First) && (uint)(First + Base + n) < (uint)bitmaps;

    /// <summary>EntityImage::ValidateAnim @00577BF0: true when the list is empty, over 100 frames or starts with 255
    /// (SetAnim then just stops); else every frame up to a 255 must be a valid pose, and a 255 before the last byte
    /// must jump back (its target &lt; its own index).</summary>
    public bool ValidateAnim(ReadOnlySpan<byte> a, int bitmaps)
    {
        int n = a.Length;
        if (n == 0 || n > 100 || a[0] == 255) return true;
        for (int i = 0; i < n; i++)
        {
            if (a[i] == 255) return i >= n - 1 || a[i + 1] < i;
            if (!ValidatePose(a[i], bitmaps)) return false;
        }
        return true;
    }

    /// <summary>EntityImage::SetBaseAndCurrentIndex @00577C60: First + b inside the sprite file and b &lt; Count
    /// (unsigned), and the running animation (+0x1DC frames) still valid from the new base; else the base is kept.
    /// Despite the name the image shown (+0x14) doesn't change.</summary>
    public bool SetBase(int b, int bitmaps)
    {
        if ((uint)(First + b) >= (uint)bitmaps || (uint)b >= (uint)Count) return false;
        int old = Base;
        Base = b;
        if (ValidateAnim(anim.AsSpan(0, length), bitmaps)) return true;
        Base = old;
        return false;
    }

    /// <summary>EntityImage::SetPose @00577580: stops the animation (+0x1DC = 0) and shows Base + n.</summary>
    public void SetPose(int n) { length = 0; Image = Base + n; }

    /// <summary>The animation fields as EntityImage saves them.</summary>
    internal (byte[] Frames, int Length, int Index, int Rate, int Counter) AnimState => (anim, length, index, rate, counter);

    /// <summary>SetFrameRate @00577B60: FRAT 0 is ignored; otherwise the counter restarts.</summary>
    public void SetFrameRate(int r) { if (r != 0) { rate = r; counter = 0; } }

    /// <summary>EntityImage::Animate @00577CE0.</summary>
    public void Animate()
    {
        if (length == 0) return;
        if (++counter % rate != 0) return;
        int f = anim[index];
        if (f == 255) { index = index + 1 < length ? anim[index + 1] : 0; f = anim[index]; }
        Image = Base + f;
        if ((uint)(First + Image) >= (uint)(Count + First)) Image = 0;   // +0x14 = +0x1C: the first image, not the base
        if (++index >= length) length = 0;
    }

    /// <summary>A C2E save's animation state (EntityImage +anim, index, rate, counter). An empty list is over.</summary>
    public void RestoreAnim(byte[] frames, int index, int rate, int counter)
    {
        SetAnim(frames);
        if (length > 0) this.index = index;
        this.rate = rate == 0 ? 1 : rate;
        this.counter = counter;
    }

    /// <summary>EntityImage::SetGallery @00577050 as GALL calls it (base = first image, pose 0, true): the first image
    /// (+0x1C) and the image shown (+0x14) become <paramref name="first"/>; the absolute base (+0x18 = First + Base), the
    /// count (+0x44) and a running animation are kept, so Base is re-counted from the new first image.</summary>
    public void SetGallery(string sprite, int first)
    {
        int absBase = First + Base;
        Sprite = sprite; First = first; Base = absBase - first; Image = 0;
        // ClonedEntityImage::SetGallery @00578860 (the override): loads the new file unrecoloured, base 0
        if (Tint != null || Cloned != null) { Tint = NeutralTint; Base = 0; Cloned = null; CloneBase = 0; }
    }

    /// <summary>TINT: SimpleAgent::Tint @004B4520 / CompoundPart::Tint @004A6DC0 swap the image for a ClonedEntityImage
    /// (@00578680; SetGallery with the same first image): the count (+0x44) becomes the whole gallery's bitmap count
    /// (not minus First), the absolute base the first image, the animation is gone, and SetPose(old pose) shows
    /// Base + pose. Pixel colours are presentation. DS fruit rely on it: NEW: SIMP ... 10 97 then TINT then BASE 15.</summary>
    public void Retint(int bitmaps, bool reset = false, short[]? tint = null)
    {
        Tint = tint ?? NeutralTint;   // cloned from the file each time, so tints don't add up
        Cloned = null;
        Lines = null;
        (AlphaOn, Alpha) = (false, 0);   // a new EntityImage: CreateClonedEntityImage @004B45C0 doesn't copy ALPH
        // TINO (param true): count 1, pose 0 (CompoundPart::Tint @004A6DC0, SimpleAgent::Tint @004B4520: SetPose(~-flag & pose))
        int pose = reset ? 0 : Image - Base;
        if (reset) bitmaps = 1;
        Count = bitmaps; Base = 0; length = 0; Image = pose;
    }

    /// <summary>UCLN: UnClone replaces a cloned image by a plain EntityImage of the same file (a simple agent's pose goes
    /// to 0, a compound part's is kept; checked against DS by <c>ucln.cos</c>).</summary>
    public void UnClone(int bitmaps, bool keepPose)
    {
        int pose = keepPose ? Image - Base : 0;
        Tint = null; Cloned = null; Lines = null;
        (AlphaOn, Alpha) = (false, 0);
        Count = bitmaps; Base = 0; length = 0; Image = pose;
    }

    public void Save(BinaryWriter o)
    {
        o.Write(Sprite); o.Write(First); o.Write(Count); o.Write(RelX); o.Write(RelY);
        o.Write(Base); o.Write(Plane); o.Write(ButtonMessage); o.Write(ButtonPixel); o.Write(PixelPerfect); o.Write(Image); o.Write(anim); o.Write(length); o.Write(index); o.Write(rate); o.Write(counter);
        o.Write(Camera != null); Camera?.Write(o);
        o.Write(Text != null); Text?.Write(o);
        o.Write(Hidden);
        o.Write(HoverAnim != null);
        if (HoverAnim != null) { o.Write(HoverAnim.Length); o.Write(HoverAnim); o.Write(ButtonAnim.Length); o.Write(ButtonAnim); }
    }

    public static ImagePart Load(BinaryReader i)
    {
        var p = new ImagePart(i.ReadString(), i.ReadInt32(), i.ReadInt32(), i.ReadDouble(), i.ReadDouble())
                { Base = i.ReadInt32(), Plane = i.ReadInt32(), ButtonMessage = i.ReadInt32(), ButtonPixel = i.ReadBoolean(), PixelPerfect = i.ReadBoolean(), Image = i.ReadInt32() };
        i.ReadBytes(100).CopyTo(p.anim, 0);
        p.length = i.ReadInt32(); p.index = i.ReadInt32(); p.rate = i.ReadInt32(); p.counter = i.ReadInt32();
        if (i.ReadBoolean()) p.Camera = MainCamera.Read(i);
        if (i.ReadBoolean()) p.Text = TextPart.Read(i);
        p.Hidden = i.ReadBoolean();
        if (i.ReadBoolean()) { p.HoverAnim = i.ReadBytes(i.ReadInt32()); p.ButtonAnim = i.ReadBytes(i.ReadInt32()); }
        return p;
    }
}
