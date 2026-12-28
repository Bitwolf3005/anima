using System;
using System.Buffers.Binary;
using System.IO;

namespace Anima.C2E.Files;

/// <summary>The <c>.c16</c> / <c>.s16</c> sprite galleries.</summary>
public static class SpriteFile
{
    public sealed record Frame(int W, int H, ushort[] Px, bool[] Solid);

    /// <summary>The header: flags, count, then per frame offset, w, h and (h - 1) line
    /// offsets; each line is runs of (count &lt;&lt; 1 | 1, pixels) or (count &lt;&lt; 1) transparent, ending in 0.</summary>
    public static (bool rgb565, Frame[] frames) Read(byte[] d)
    {
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(d);
        int n = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4));
        bool compressed = (flags & 2) != 0;
        int p = 6;
        var frames = new Frame[n];
        var heads = new (int off, int w, int h, int[] lines)[n];
        for (int i = 0; i < n; i++)
        {
            int off = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p)), w = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 4)),
                h = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 6));
            p += 8;
            var lines = new int[compressed ? Math.Max(h - 1, 0) : 0];
            for (int y = 0; y < lines.Length; y++, p += 4) lines[y] = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p));
            heads[i] = (off, w, h, lines);
        }
        for (int i = 0; i < n; i++)
        {
            var (off, w, h, lines) = heads[i];
            var px = new ushort[w * h];
            var solid = new bool[w * h];
            if (!compressed)
            {
                for (int k = 0; k < w * h; k++) { px[k] = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2 * k)); solid[k] = px[k] != 0; }
                p += 2 * w * h;
            }
            else
                for (int y = 0; y < h; y++)
                {
                    int q = y == 0 ? off : lines[y - 1], x = 0;
                    while (true)
                    {
                        int t = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(q));
                        q += 2;
                        if (t == 0) break;
                        int cnt = t >> 1;
                        if ((t & 1) != 0)
                            for (int k = 0; k < cnt && x < w; k++, x++, q += 2)
                            {
                                px[y * w + x] = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(q));
                                solid[y * w + x] = true;
                            }
                        else x += cnt;
                    }
                }
            frames[i] = new Frame(w, h, px, solid);
        }
        return ((flags & 1) != 0, frames);
    }

    /// <summary>A gallery's first frame size and frame count from its header (flags, count, then offset/width/height per
    /// frame); null if empty.</summary>
    public static (int w, int h, int n)? Size(string path)
    {
        using var f = File.OpenRead(path);
        var b = new byte[14];
        if (f.Read(b, 0, 14) < 14 || BitConverter.ToUInt16(b, 4) == 0) return null;
        return (BitConverter.ToUInt16(b, 10), BitConverter.ToUInt16(b, 12), BitConverter.ToUInt16(b, 4));
    }

    /// <summary>A one-frame RGB565 <c>.s16</c>, as CameraSprite::SaveAsSpriteFile @0057CF90 writes it.</summary>
    public static void WriteRgb565(string path, int width, int height, ReadOnlySpan<ushort> pixels)
    {
        using var o = new BinaryWriter(File.Create(path));
        o.Write(1); o.Write((ushort)1); o.Write(14); o.Write((ushort)width); o.Write((ushort)height);
        foreach (ushort c in pixels) o.Write(c);
    }
}
