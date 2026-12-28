namespace Anima.C2E.Map;

/// <summary>What the CA update reads of a <see cref="Door"/> or a <see cref="Link"/>: two rooms (indices into the world's
/// rooms) and each room's weight, (perm/100)^2 x length / that room's perimeter (CalculateRoomPermiabilityAndDoorage
/// @00514D30; Door +44/+48, Link +14/+18). <see cref="C2EWorld.CaDoors"/> holds the links first, then the two-room doors.</summary>
public abstract class CaDoor
{
    /// <summary>The two rooms as world indices (set by <see cref="MapEditor.Sync"/>; -1 for a wall).</summary>
    public int A = -1, B = -1;
    /// <summary>Door +0x10/+0x14, Link +4/+8: the two rooms as map ids (-1 for none).</summary>
    public int RoomA = -1, RoomB = -1;
    public float WA, WB;
    public int Perm = 100;
    /// <summary>A door's length (Door +30) or a link's distance (Link +10): what the weights are recalculated from.</summary>
    public float Length;
    public bool IsLink => this is Link;
}
