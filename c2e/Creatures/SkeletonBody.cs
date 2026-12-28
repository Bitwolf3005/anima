using System.Text;

namespace Anima.C2E.Creatures;

/// <summary>The fixed data a skeleton needs, per creature and life stage: the 16 frames of att points
/// of parts a..n (head 5 points, body 6, limbs 2; <see cref="AttFile.Read"/>) and the head
/// sprite's size, which the bounding box uses.</summary>
public sealed record SkeletonBody(int[][][] Att, int HeadW, int HeadH)
{
    /// <summary>The head sprite's image count (CreatureHead +0x364).</summary>
    public int HeadCount;
    /// <summary>The head sprite's file stem at this stage (ValidFsp's nearest match, e.g. "a40f"): FACE's string.</summary>
    public string HeadStem = "";
    /// <summary>Each part's image size (a..q; every frame of a DS part file has one size), 0 = no file; for VISI.</summary>
    public int[] W = new int[BodySprites.Parts], H = new int[BodySprites.Parts];
    /// <summary>Parts o, p, q (ears, hair): their own att's 16 frames of (x0, y0, x1, y1), or null with no file
    /// (GetLimbData @0042BBA0 then returns its static buffer as left by the last read: <see cref="Skeleton.Built"/>).</summary>
    public int[][]?[] EarAtt = new int[3][][];
    /// <summary>Each part's file stem, image count (frames of its .c16) and appearance-gene variant and species
    /// (a..q): what a saved creature's body parts hold.</summary>
    public string[] Stem = Enumerable.Repeat("", BodySprites.Parts).ToArray();
    public int[] Images = new int[BodySprites.Parts];
    public (int Variant, int Species)[] Look = new (int, int)[BodySprites.Parts];
    /// <summary>Each part's clothing file stem and image count (BodyPartOverlay's gallery), "" and 0 with no file.</summary>
    public string[] OverlayStem = Enumerable.Repeat("", BodySprites.Parts).ToArray();
    public int[] OverlayImages = new int[BodySprites.Parts];
    /// <summary>The head overlay's image size.</summary>
    public int OverlayHeadW, OverlayHeadH;
}
