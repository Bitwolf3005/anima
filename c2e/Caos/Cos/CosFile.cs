using System.Text;

namespace Anima.C2E.Caos;

/// <summary>
/// A .cos file split the way CosInstaller::ReadScriptStream @0055BA40 does it.
/// Lines come from GetLineCompatibleMunch @00547E80: leading spaces, tabs and CRs and blank lines
/// are skipped, bytes 0x80-0xFF are dropped, a trailing CR is cut, at most 1024 bytes per line.
/// Keywords are matched case-sensitively at the line start with strncmp: "scrp" reads the classifier
/// (the rest of that line is dropped) and takes lines up to "endm"; "rscr" takes the removal script up
/// to "endm" and ends the file; "iscr" and "*" lines are skipped; any other line starts install code
/// that runs up to "endm", "scrp" or "rscr". Each piece is its lines + " " each.
/// </summary>
public sealed class CosFile
{
    public List<CosEventScript> Events { get; } = [];
    public List<string> Install { get; } = [];
    public string? Remove { get; private set; }

    /// <summary>Reads a file as the engine's filebuf does in text mode (CRLF to LF, Ctrl-Z ends it).</summary>
    public static CosFile Load(string path, bool keepRemove = false)
    {
        byte[] b = File.ReadAllBytes(path);
        int z = Array.IndexOf(b, (byte)0x1A);
        return Parse(z < 0 ? b : b[..z], keepRemove);
    }

    /// <summary>Splits the bytes. keepRemove = ReadScriptStream's third flag (false when loading bootstrap
    /// files: reading stops at "rscr" and the removal script is not kept).</summary>
    public static CosFile Parse(byte[] src, bool keepRemove = false)
    {
        var f = new CosFile();
        var r = new Reader(src);
        string line = r.Line();
        while (true)
        {
            if (Is(line, "scrp"))
            {
                var w = line.Split([' ', '\t', '\r', '\n', '\v', '\f'], StringSplitOptions.RemoveEmptyEntries);
                int Arg(int i) => i < w.Length && int.TryParse(w[i], out int v) ? v : 0;
                var body = new System.Text.StringBuilder();
                while (!r.Eof && !Is(line, "endm"))
                {
                    line = r.Line();
                    if (!Is(line, "endm") && !Is(line, "*")) body.Append(line).Append(' ');
                }
                f.Events.Add(new(Arg(1), Arg(2), Arg(3), Arg(4), body.ToString()));
            }
            else if (Is(line, "rscr"))
            {
                if (keepRemove)
                {
                    var body = new System.Text.StringBuilder();
                    while (!r.Eof && !Is(line, "endm"))
                    {
                        line = r.Line();
                        if (!Is(line, "endm") && !Is(line, "*")) body.Append(line).Append(' ');
                    }
                    f.Remove = body.ToString();
                }
                return f;
            }
            else if (!Is(line, "iscr") && !Is(line, "*"))
            {
                var body = new System.Text.StringBuilder();
                if (!Is(line, "endm")) body.Append(line).Append(' ');
                while (!r.Eof && !Is(line, "endm") && !Is(line, "scrp") && !Is(line, "rscr"))
                {
                    line = r.Line();
                    if (!Is(line, "endm") && !Is(line, "scrp") && !Is(line, "*") && !Is(line, "rscr"))
                        body.Append(line).Append(' ');
                }
                f.Install.Add(body.ToString());
            }
            if (!Is(line, "scrp") && !Is(line, "rscr"))
            {
                line = r.Line();
                if (r.Eof) return f;
            }
        }
    }

    static bool Is(string line, string kw) => line.StartsWith(kw, StringComparison.Ordinal);

    /// <summary>GetLineCompatibleMunch over a text-mode stream.</summary>
    sealed class Reader(byte[] b)
    {
        int pos;
        public bool Eof { get; private set; }

        public string Line()
        {
            var s = new System.Text.StringBuilder();
            bool started = false;
            int c;
            do
            {
                c = Get();
                if (c >= 0 && c < 0x80 && c != '\n' && (started || (c != ' ' && c != '\t' && c != '\r')))
                {
                    s.Append((char)c);
                    started = true;
                }
            } while (!Eof && s.Length < 1024 && (c != '\n' || !started));
            if (s.Length > 0 && s[^1] == '\r') s.Length--;
            return s.ToString();
        }

        int Get()
        {
            if (pos >= b.Length) { Eof = true; return -1; }
            byte c = b[pos++];
            if (c == '\r' && pos < b.Length && b[pos] == '\n') c = b[pos++];   // text mode: CRLF -> LF
            return c;
        }
    }

    /// <summary>The .cos files of a bootstrap folder in the engine's order (CosInstaller::LoadCosFiles
    /// @0055ADC0: std::sort of the names, byte order; names ending ".cos", case-sensitive).</summary>
    public static IEnumerable<string> FolderFiles(string dir) =>
        Directory.GetFiles(dir).Select(Path.GetFileName).OfType<string>()
            .Where(n => n.Length > 3 && n.EndsWith(".cos", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(n => Path.Combine(dir, n));
}
