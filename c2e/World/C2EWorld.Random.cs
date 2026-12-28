namespace Anima.C2E.World;

/// <summary>The world's random number streams: RandQD1 (CAOS RAND, <see cref="C2EWorld.Idum"/>) and MSVCRT rand().
/// On the world, not on Embodiment, since the engine world draws from them too.</summary>
public sealed partial class C2EWorld
{
    /// <summary>MSVCRT's rand() state (holdrand). DS draws RTAR's and STAR's pick from it, not from RandQD1; App::Init
    /// seeds it with srand(real time + time stamp + 1) @0054DDF7, so no run can match DS's picks: ours is seeded
    /// from the world seed and saved, and keeps RAND's stream (<see cref="Idum"/>) as DS's.</summary>
    public uint CrtHoldRand;

    /// <summary>MSVCRT rand(): holdrand · 214013 + 2531011, bits 16..30.</summary>
    public int CrtRand()
    {
        unchecked { CrtHoldRand = CrtHoldRand * 214013u + 2531011u; }
        return (int)((CrtHoldRand >> 16) & 0x7FFF);
    }

    /// <summary>A number from <paramref name="lo"/> to <paramref name="hi"/> (CAOS RAND),
    /// GeneralHandlers::IntegerRV_RAND @00464700: RandQD1's LCG, the bounds either way round.
    /// The range times the top 15 bits wraps in 32 bits and is shifted signed, as in DS, so a
    /// range wider than 65536 can give numbers outside it.</summary>
    public int Rand(int a, int b)
    {
        int lo = Math.Min(a, b), hi = Math.Max(a, b);
        unchecked
        {
            Idum = Idum * 0x19660Du + 0x3C6EF35Fu;
            return ((int)((uint)(hi - lo + 1) * (Idum >> 17)) >> 15) + lo;
        }
    }
}
