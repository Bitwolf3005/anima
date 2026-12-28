namespace Anima.C2E.Map;

/// <summary>The links on the running map (they head the world's <c>CaDoors</c>) and the door weight; LINK and DOOR go
/// through the builder (<see cref="MapBuilder.SetLink"/>, <see cref="MapBuilder.SetDoorPerm"/>).</summary>
public sealed class MapLinks(List<CaDoor> caDoors)
{
    /// <summary>The number of links, which head the CaDoors list (the CA's summing order).</summary>
    public int Count()
    {
        int n = 0;
        while (n < caDoors.Count && caDoors[n].IsLink) n++;
        return n;
    }

    /// <summary>The weight before the division by a room's perimeter. The engine's 0.01 is a 4-byte float
    /// (0x5ACE80), and only the quotient is rounded to float.</summary>
    internal static double DoorWeight(int perm, float length)
    {
        double v = perm * (double)0.01f;
        return v * length * v;
    }
}
