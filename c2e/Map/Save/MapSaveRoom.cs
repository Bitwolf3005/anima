namespace Anima.C2E.Map;

/// <summary>A saved room's music and Room +0xCC (the lowest door permeability).</summary>
public sealed record MapSaveRoom(string Music, int Xcc)
{
    /// <summary>Room +0x1C4[0] as the save has it (the CA's scratch value).</summary>
    public float CaNew { get; init; }
}
