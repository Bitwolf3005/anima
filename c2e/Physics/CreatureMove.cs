namespace Anima.C2E.Physics;

/// <summary>The outcome of one creature movement tick: a hit (event 6 with <see cref="Vc"/> as P1/P2 and
/// <see cref="Wall"/> as WALL), and a landing (+0xC10 = 1, <see cref="Foot"/> the new down foot: 0 left, 1 right).</summary>
public struct CreatureMove
{
    public bool Hit, Landed;
    public int Wall, Foot;
    public (double X, double Y) Vc;
}
