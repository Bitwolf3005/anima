using System.Globalization;

namespace Anima.C2E.Caos;

/// <summary>How the engine turns numbers into CAOS values and text: OUTV's float format and float-to-int rounding.</summary>
public static class CaosFormat
{
    /// <summary>
    /// OUTV of a float: MSVC printf("%f") of the float widened to double. MSVC prints at most 17
    /// significant digits and pads with zeros (live: 1e20 → "100000002004087730000.000000").
    /// </summary>
    public static string Float(float v)
    {
        double d = v;
        if (Math.Abs(d) < 1e17)
        {
            // DS's VC runtime %f rounds an exact half away from zero (9365.4765625 -> .476563); .NET rounds
            // it to even. A tie at 6 decimals has at most 7 fractional digits, i.e. d * 128 is whole: then F7 is exact.
            if (d * 128.0 == Math.Floor(d * 128.0) && d.ToString("F7", CultureInfo.InvariantCulture) is { } s7 && s7[^1] == '5')
                return Math.Round(decimal.Parse(s7, CultureInfo.InvariantCulture),
                    6, MidpointRounding.AwayFromZero).ToString("F6", CultureInfo.InvariantCulture);
            return d.ToString("F6", CultureInfo.InvariantCulture);
        }
        string e = d.ToString("E16", CultureInfo.InvariantCulture);     // -d.dddddddddddddddde+XXX
        int ei = e.IndexOf('E');
        int exp = int.Parse(e[(ei + 1)..], CultureInfo.InvariantCulture);
        bool neg = e[0] == '-';
        string digits = e[(neg ? 1 : 0)..ei].Replace(".", "");
        string whole = digits.Length > exp + 1 ? digits[..(exp + 1)] : digits.PadRight(exp + 1, '0');
        return (neg ? "-" : "") + whole + ".000000";
    }

    /// <summary>x87 FISTP under the default control word: round half to even.</summary>
    public static int RoundToInt(float v) => (int)Math.Round((double)v, MidpointRounding.ToEven);
}
