namespace Anima.C2E.Map;

/// <summary>What only a C2E save keeps, for <see cref="SaveBuild"/> to write it back.</summary>
public sealed class MapSaveKept
{
    public int X4 { get; set; }
    public int X3e9c { get; set; }
    public int LastRoom { get; set; }
    public int LastMetaroom { get; set; }
    public float[] V4214 { get; set; } = new float[2];
    public int[] FreeIds { get; set; } = [];
    /// <summary>Each door's saved +44/+48, as they are (garbage on a one-room door).</summary>
    public float[][] Walls { get; set; } = [];
    public Dictionary<int, MapSaveRoom> Rooms { get; set; } = [];
    public Dictionary<int, MapSaveMeta> Metarooms { get; set; } = [];
}
