namespace Anima.C2E.Ports;

/// <summary>An agent's port: PRT: INEW / ONEW. Port @ ctor 004A7410 / 004AA790: name, description, the offset
/// from the owner's position (+0x28/+0x2C) and the owner's handle (+0x24).</summary>
public abstract class Port
{
    public long Owner;
    public string Name = "", Description = "";
    public float X, Y;
}
