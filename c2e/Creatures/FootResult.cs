namespace Anima.C2E.Creatures;

/// <summary>What <see cref="WorldMap.TestNewUpFoot"/> gives back (Map::TestNewUpFootInRoomSystem's
/// out parameters).</summary>
public struct FootResult
{
    /// <summary>The new down foot (+0x139C).</summary>
    public float DownX, DownY;
    /// <summary>Slope loci: +0x2A4C (up) and +0x2A50 (down), sensorimotor 10 and 11.</summary>
    public float SlopeUp, SlopeDown;
    /// <summary>A wall stopped the step; WallSide (+0xC14) is 1 if it was on the right.</summary>
    public bool Blocked;
    public int WallSide;
    /// <summary>The up foot became the down foot (flip +0x139B).</summary>
    public bool Swap;
    /// <summary>Neither foot found a floor: the creature falls.</summary>
    public bool Fall;
}
