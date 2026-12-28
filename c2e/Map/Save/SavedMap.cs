namespace Anima.C2E.Map;

/// <summary>A C2E save's map (<see cref="SaveExport.Map"/>): the <see cref="MapBuilder"/> (rooms, doors, links, grid,
/// metarooms and <see cref="MapBuilder.Kept"/>, taken as saved) and what the builder doesn't hold, which
/// <see cref="C2EWorld.LoadMap"/> puts into the world: each room's CA values, the CA rate table and phase, the bounds.</summary>
public sealed class SavedMap
{
    public required MapBuilder Builder { get; init; }
    /// <summary>Per room id: the 20 CA values, the two before them, Room +0x1C4[1] (input).</summary>
    public Dictionary<int, (float[] Ca, float[] Prev, float[] Prev2, float Input)> RoomCa { get; init; } = [];
    /// <summary>[type 16][ca 20][gain, loss, diffusion, sqrt].</summary>
    public float[][][] CaRates { get; init; } = [];
    /// <summary>Map +0x5B24, the CA the next update takes.</summary>
    public int CaPhase { get; init; }
    public int WorldTick { get; init; }
    /// <summary>min x, min y, max x, max y of the rooms.</summary>
    public float[] Bounds { get; init; } = new float[4];
}
