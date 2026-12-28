
namespace Anima.C2E.Vehicles;

/// <summary>A vehicle's own fields (Vehicle +0xCD0..+0xCF8, Write @004BC0E0): the cabin box relative to the agent
/// (CABN left top right bottom: +cd4 +cd0 +cd8 +cdc), CABP plane (+ce0), CABW capacity (+ce4, 0 = no limit),
/// CABV (+ce8) and the passengers in boarding order (+cec).</summary>
public sealed class Cabin
{
    public float Left, Top, Right, Bottom;
    public int Plane, Capacity, Cabv;
    public readonly List<long> Passengers = [];

    public void Save(BinaryWriter o)
    {
        o.Write(Left); o.Write(Top); o.Write(Right); o.Write(Bottom); o.Write(Plane); o.Write(Capacity); o.Write(Cabv);
        o.Write(Passengers.Count);
        foreach (long p in Passengers) o.Write(p);
    }

    public static Cabin Load(BinaryReader i)
    {
        var c = new Cabin { Left = i.ReadSingle(), Top = i.ReadSingle(), Right = i.ReadSingle(), Bottom = i.ReadSingle(),
                            Plane = i.ReadInt32(), Capacity = i.ReadInt32(), Cabv = i.ReadInt32() };
        for (int n = i.ReadInt32(); n > 0; n--) c.Passengers.Add(i.ReadInt64());
        return c;
    }
}
