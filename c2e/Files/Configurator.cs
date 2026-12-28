using System.Text;

namespace Anima.C2E.Files;

/// <summary>Configurator (engine.exe): a "key value" file such as user.cfg or machine.cfg. Load is Snarf @0053B050 /
/// ParseLine @0053AE50, the writing is Expand @0053B3D0 and Flush @0053A4C0.</summary>
public sealed class Configurator
{
    static readonly Encoding Latin1 = Encoding.Latin1;
    static readonly char[] Special = { ' ', '\n', '\r', '\t', '"', '\\' };   // the string @00607ae0

    readonly string path;
    readonly SortedDictionary<string, string> values = new(StringComparer.Ordinal);   // std::map<string, string>
    bool dirty;

    public Configurator(string path)
    {
        this.path = path;
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadAllLines(path, Latin1))
        {
            int at = 0;
            string? key = Token(line, ref at);
            if (key == null) continue;                                       // blank or # comment
            string? value = Token(line, ref at);
            if (value != null) values[key] = value;
        }
    }

    static string? Token(string s, ref int at)
    {
        while (at < s.Length && char.IsWhiteSpace(s[at])) at++;
        if (at >= s.Length || s[at] == '#') return null;
        bool quoted = s[at] == '"';
        if (quoted) at++;
        var t = new StringBuilder();
        for (; at < s.Length; at++)
        {
            char c = s[at];
            if (quoted && c == '"') { at++; break; }
            if (!quoted && char.IsWhiteSpace(c)) break;
            if (quoted && c == '\\' && at + 1 < s.Length)
                c = s[++at] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', var other => other };
            t.Append(c);
        }
        return t.ToString();
    }

    static string Expand(string s)
    {
        if (s.IndexOfAny(Special) < 0) return s;
        return "\"" + s.Replace(@"\", @"\\").Replace("\"", "\\\"").Replace("\n", @"\n").Replace("\r", @"\r").Replace("\t", @"\t") + "\"";
    }

    public string? Get(string key) => values.GetValueOrDefault(key);

    public int Get(string key, int otherwise) => int.TryParse(Get(key), out int v) ? v : otherwise;

    public void Set(string key, string value) { values[key] = value; dirty = true; }

    public void Set(string key, int value) => Set(key, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Only after a Set: the whole map in key order (comments are lost), through a second file.</summary>
    public void Flush()
    {
        if (!dirty) return;
        var text = new StringBuilder();
        foreach (var (key, value) in values) text.Append(Expand(key)).Append(' ').Append(Expand(value)).Append("\r\n");
        File.WriteAllText(path + ".tmp", text.ToString(), Latin1);
        File.Move(path + ".tmp", path, overwrite: true);
        dirty = false;
    }
}
