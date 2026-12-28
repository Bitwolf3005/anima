#if NET6_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Anima.C2E.Files;

/// <summary>The PRAY container: "PRAY", then chunks of type[4], name[128], stored size, size, flags, data;
/// flag 1 = zlib-compressed.</summary>
public static class PrayFile
{
    const int Header = 4 + 128 + 12;

    public readonly record struct Chunk(string Type, string Name, int DataPos, int Stored, int Size, uint Flags);

    public static bool IsPray(ReadOnlySpan<byte> d) => d.Length >= 4 && d[0] == 'P' && d[1] == 'R' && d[2] == 'A' && d[3] == 'Y';

    /// <summary>The chunk headers, as PrayManager::AddFile @0056EB10 reads them: none unless the file starts "PRAY",
    /// and it stops where no whole header is left.</summary>
    public static IEnumerable<Chunk> Index(byte[] data)
    {
        if (!IsPray(data)) yield break;
        for (int p = 4; p + Header <= data.Length;)
        {
            string type = Encoding.Latin1.GetString(data, p, 4);
            int n = Array.IndexOf(data, (byte)0, p + 4, 128);
            string name = Encoding.Latin1.GetString(data, p + 4, (n < 0 ? p + 132 : n) - (p + 4));
            int stored = (int)BitConverter.ToUInt32(data, p + 132), size = (int)BitConverter.ToUInt32(data, p + 136);
            yield return new Chunk(type, name, p + Header, stored, size, BitConverter.ToUInt32(data, p + 140));
            p += Header + stored;
        }
    }

    /// <summary>A chunk's data from its stored bytes.</summary>
    public static byte[] Unpack(byte[] stored, uint flags, int size)
    {
        if ((flags & 1) == 0) return stored;
        using var z = new ZLibStream(new MemoryStream(stored), CompressionMode.Decompress);
        var o = new MemoryStream(size);
        z.CopyTo(o);
        return o.ToArray();
    }

    /// <summary>Append one zlib-compressed chunk; a new file gets "PRAY" first.</summary>
    public static void Append(string outFile, string type, string name, byte[] data)
    {
        bool exists = File.Exists(outFile);
        var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true)) z.Write(data);
        using var o = new FileStream(outFile, exists ? FileMode.Append : FileMode.Create);
        var w = new BinaryWriter(o);
        if (!exists) w.Write(Encoding.ASCII.GetBytes("PRAY"));
        var hdr = new byte[128];
        Encoding.Latin1.GetBytes(name.Length > 128 ? name[..128] : name).CopyTo(hdr, 0);
        w.Write(Encoding.ASCII.GetBytes(type));
        w.Write(hdr);
        w.Write((uint)packed.Length); w.Write((uint)data.Length); w.Write(1u);
        w.Write(packed.ToArray());
    }

    /// <summary>StringIntGroup::SaveToStream @00572DC0.</summary>
    public static byte[] TagBlock(SortedDictionary<string, int> ints, SortedDictionary<string, string> strs)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write((uint)ints.Count);
        foreach (var (k, v) in ints) { w.Write((uint)k.Length); w.Write(Encoding.Latin1.GetBytes(k)); w.Write(v); }
        w.Write((uint)strs.Count);
        foreach (var (k, v) in strs)
        {
            w.Write((uint)k.Length); w.Write(Encoding.Latin1.GetBytes(k));
            w.Write((uint)v.Length); w.Write(Encoding.Latin1.GetBytes(v));
        }
        return ms.ToArray();
    }

    /// <summary>StringIntGroup::StringIntGroup(istream&amp;) @00572590: u32 n × (u32 len, name, i32), then
    /// u32 n × (u32 len, name, u32 len, value). A short block ends early.</summary>
    public static (Dictionary<string, int> ints, Dictionary<string, string> strings) Tags(byte[] d)
    {
        var ints = new Dictionary<string, int>(); var strs = new Dictionary<string, string>();
        int p = 0;
        uint U() { if (p + 4 > d.Length) return 0; uint v = BitConverter.ToUInt32(d, p); p += 4; return v; }
        string S() { int n = (int)Math.Min(U(), (uint)(d.Length - p)); var r = Encoding.Latin1.GetString(d, p, n); p += n; return r; }
        for (uint n = U(); n > 0 && p < d.Length; n--) { var k = S(); ints[k] = (int)U(); }
        for (uint n = U(); n > 0 && p < d.Length; n--) { var k = S(); strs[k] = S(); }
        return (ints, strs);
    }
}
#endif
