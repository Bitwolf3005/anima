using System.Text;

namespace Anima.C2E.Caos;

/// <summary>A script's input stream (FILE IOPE): the file's text, read forward.</summary>
public sealed class CaosInput
{
    string text = "";
    int at;
    /// <summary>istream::good: false after a failed open or once a read hit the end.</summary>
    public bool Good { get; private set; }

    public static CaosInput Open(string? path) => path != null && File.Exists(path)
        ? new CaosInput { text = File.ReadAllText(path, Encoding.Latin1), Good = true }
        : new CaosInput();

    /// <summary>FILE GLOB: the listing is a stream of its own text (count, then one name per line).</summary>
    public static CaosInput FromText(string text) => new CaosInput { text = text, Good = true };

    /// <summary>istream &gt;&gt; number (INNI/INNF): skip white space, take the run of characters that is not white space.
    /// Reaching the end sets eofbit, so INOK goes false.</summary>
    string? Token()
    {
        if (!Good) return null;
        while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
        int start = at;
        while (at < text.Length && !char.IsWhiteSpace(text[at])) at++;
        if (at >= text.Length) Good = false;
        return at > start ? text[start..at] : null;
    }

    public int Int() => int.TryParse(Token(), out int v) ? v : 0;
    public float Float() => float.TryParse(Token(), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;

    public string Line()
    {
        if (!Good) return "";
        int end = text.IndexOf('\n', at);
        if (end < 0) { Good = false; end = text.Length; }
        string line = text[at..end].TrimEnd('\r');
        at = Math.Min(end + 1, text.Length);
        return line;
    }
}
