using Anima.C2E.Life;

namespace Anima.C2E.Creatures;

/// <summary>The creatures' body art a world reads: the att join points per life stage and the body-part sprite files
/// (the game folder's Body Data and Images, <see cref="BodySprites"/>). Null on a world: creatures do not walk.</summary>
public interface IBodyArt
{
    /// <summary>The att points and head size for a creature at that life stage; null if a part has no file.</summary>
    SkeletonBody? Body(Creature c, int stage);
    /// <summary>LIMB's nearest body-part sprite (ValidFsp(part, species, sex, age, variant), ".c16"): the file path or null.</summary>
    string? LimbFile(int part, int species, int sex, int age, int variant);
}
