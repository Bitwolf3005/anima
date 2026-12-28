using System;

namespace Anima.C2E.Files;

/// <summary>A metaroom background (<c>.blk</c>): flags, tiles across, tiles down, tile
/// count, then 8-byte tile headers (offsets ignored, as the engine does) and 128x128 tiles in column-major order.</summary>
public static class BlkFile
{
    public const int Tile = 128;

    /// <summary><c>Pixels</c>: the tiles one after another, each <see cref="Tile"/> rows of <see cref="Tile"/>.</summary>
    public static (bool Rgb565, int TilesWide, int TilesHigh, ushort[] Pixels) Read(byte[] d)
    {
        bool rgb565 = (BitConverter.ToUInt32(d, 0) & 1) != 0;
        int tw = BitConverter.ToUInt16(d, 4), th = BitConverter.ToUInt16(d, 6), n = BitConverter.ToUInt16(d, 8);
        int p = 10 + 8 * n;
        var px = new ushort[n * Tile * Tile];
        for (int i = 0; i < px.Length; i++, p += 2) px[i] = BitConverter.ToUInt16(d, p);
        return (rgb565, tw, th, px);
    }
}
