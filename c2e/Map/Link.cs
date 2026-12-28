namespace Anima.C2E.Map;

/// <summary>A DS Link (CAOS LINK): two rooms the CA flows between without a door. Link::Write @00518300 saves +4..+18:
/// the two rooms, the strength (<see cref="CaDoor.Perm"/>), the distance (<see cref="CaDoor.Length"/>) and the weights.</summary>
public sealed class Link : CaDoor
{
}
