namespace Anima.Host;

/// <summary>A creature's tint genes (<see cref="BodySprites.TintGenes"/>); a record, so galleries cache by value.</summary>
readonly record struct Tint(int R, int G, int B, int Rotation, int Swap)
{
    public static readonly Tint Neutral = new(128, 128, 128, 128, 128);
}
