using System.IO;

namespace Anima.C2E.Files;

/// <summary>The <c>.att</c> join points of a body-part sprite.</summary>
public static class AttFile
{
    /// <summary>16 frames of (x, y) points: 5 for the head, 6 for the body, 2 for a limb, each stored as a byte.
    /// CreatureHead::GetHeadData @00421650, GetBodyData @0042B7F0, GetLimbData @0042BBA0: <c>istream &gt;&gt; long</c>
    /// into the function's own parameters, reused as locals. A failed read (no digits, overflow, end of file) leaves
    /// the variable as it was and fails every later read, so a short or broken file repeats its last good numbers, and
    /// numbers never read keep the parameter's value: (variant, age) for the head's and body's (x, y), (variant, age,
    /// sex, genus) for a limb's four. The values are the requested ones (ValidFsp's arguments), not the file's.</summary>
    public static int[][] Read(string path, int part, int genus, int sex, int age, int variant)
    {
        int per = part == 0 ? 10 : part == 1 ? 12 : 4;
        var s = new AttStream(File.ReadAllBytes(path));
        long[] v = per == 4 ? new long[] { variant, age, sex, genus } : new long[] { variant, age };
        var frames = new int[16][];
        for (int f = 0; f < 16; f++)
        {
            frames[f] = new int[per];
            for (int i = 0; i < per; i++)
            {
                s.Read(ref v[i % v.Length]);
                frames[f][i] = (byte)v[i % v.Length];
            }
        }
        return frames;
    }

    /// <summary>MSVC 6 <c>istream::operator&gt;&gt;(long&amp;)</c> (num_get::do_get, base 10): skip white space,
    /// an optional sign, digits; no digits or a value outside a long sets failbit and stores nothing; once failed
    /// (or at end of file) every later read stores nothing.</summary>
    sealed class AttStream(byte[] d)
    {
        int _p;
        bool _fail;
        public void Read(ref long v)
        {
            if (_fail) return;
            while (_p < d.Length && d[_p] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\v' or (byte)'\f') _p++;
            if (_p >= d.Length) { _fail = true; return; }
            bool neg = false;
            if (d[_p] is (byte)'+' or (byte)'-') neg = d[_p++] == '-';
            int start = _p;
            decimal n = 0;
            while (_p < d.Length && d[_p] >= '0' && d[_p] <= '9') { if (n < 1e20m) n = n * 10 + (d[_p] - '0'); _p++; }
            if (_p == start) { _fail = true; return; }
            if (neg) n = -n;
            if (n < int.MinValue || n > int.MaxValue) { _fail = true; return; }
            v = (long)n;
        }
    }
}
