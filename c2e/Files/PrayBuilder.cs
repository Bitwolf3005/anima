using System.IO.Compression;
using System.Text;

namespace Anima.C2E.Files;

/// <summary>PrayBuilder @00562370 (the engine's embedded PRAY script compiler, used by PRAY MAKE via MakeHelper @005669F0).
/// Source: a quoted language string first, then any number of
/// <c>inline TYPE "name" "file"</c> (a chunk holding the file's bytes) and <c>group TYPE "name"</c> followed by tags
/// (<c>"tag" "string"</c>, <c>"tag" 123</c>, <c>"tag" @ "file"</c> = the file's text as the string). TYPE is a four-character
/// symbol. Lexing is SimpleLexer::GetToken @005434D0 (lines starting # or * are comments, as are tokens between "(-" and "-)").
/// Every chunk goes through PrayManager::AddChunkToFile @00570BE0: created with "PRAY" if the output is new, else appended;
/// the data is always zlib-compressed. Tag blocks are StringIntGroup::SaveToStream (ints then strings, each sorted by name).</summary>
public sealed class PrayBuilder
{
    enum Tok { Eof = 0, Error = 1, Quoted = 2, Number = 3, Symbol = 4 }

    readonly StringBuilder log = new();
    readonly HashSet<string> names = new(StringComparer.Ordinal);
    /// <summary>Names of the chunks written (PRAY MAKE marks them for PRAY TEST).</summary>
    public IEnumerable<string> ChunkNames => names;
    readonly string text;
    int pos, line = 1;
    bool ok = true;

    public bool Successful => ok;
    public string Output => log.ToString();

    sealed class Abort : Exception { }

    public PrayBuilder(string inFile, string outFile, string baseDir)
    {
        log.AppendLine("Embedded PRAYBuilder now processing...");
        if (!File.Exists(inFile)) { ok = false; log.AppendLine("Oh dear, couldn't open input file " + inFile); text = ""; return; }
        text = Encoding.Latin1.GetString(File.ReadAllBytes(inFile));
        try { Run(outFile, baseDir); log.AppendLine(); log.AppendLine(); log.AppendLine("***END***"); }
        catch (Abort) { ok = false; }
    }

    (Tok, string) Next()
    {
        while (pos < text.Length)
        {
            char c = text[pos];
            if (char.IsWhiteSpace(c)) { if (c == '\n') line++; pos++; }
            else if (c is '#' or '*') { while (pos < text.Length && text[pos++] != '\n') { } line++; }
            else break;
        }
        if (pos >= text.Length) return (Tok.Eof, "");
        char ch = text[pos];
        var sb = new StringBuilder();
        if (ch == '"')
        {
            pos++;
            while (pos < text.Length)
            {
                char d = text[pos++];
                if (d == '\n') { line++; return (Tok.Error, ""); }
                if (d == '"') return (Tok.Quoted, sb.ToString());
                if (d != '\\') { sb.Append(d); continue; }
                if (pos >= text.Length) break;
                char e = text[pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\'': sb.Append('\''); break;
                    case '0': sb.Append('\0'); break;
                    case '\\': sb.Append('\\'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    default: return (Tok.Error, "");
                }
            }
            return (Tok.Quoted, sb.ToString());
        }
        if (char.IsAsciiDigit(ch))
        {
            while (pos < text.Length && char.IsAsciiDigit(text[pos])) sb.Append(text[pos++]);
            return (Tok.Number, sb.ToString());
        }
        while (pos < text.Length && text[pos] > ' ' && text[pos] < 127) sb.Append(text[pos++]);
        return (Tok.Symbol, sb.ToString());
    }

    static string TypeName(Tok t) => t switch
    {
        Tok.Eof => "End of File", Tok.Error => "***LEXER ERROR***", Tok.Quoted => "Quoted String",
        Tok.Number => "Numerical Value", Tok.Symbol => "Symbol or keyword", _ => "Unknown type",
    };

    (Tok, string) NextToken()
    {
        var (t, s) = Next();
        while (t == Tok.Symbol && s == "(-")
        {
            do (t, s) = Next(); while (t != Tok.Eof && !(t == Tok.Symbol && s == "-)"));
            if (t == Tok.Eof) { log.AppendLine("Unexpected end of file processing comment :("); throw new Abort(); }
            (t, s) = Next();
        }
        return (t, s);
    }

    (Tok, string) Expect(Tok want)
    {
        var (t, s) = NextToken();
        if (t != want)
        {
            log.AppendLine($"Error on line {line - 1}. Expecting {TypeName(want)}, got {TypeName(t)} ({s})");   // as live DS: 0-based line, no full stop
            ok = false;
            throw new Abort();
        }
        return (t, s);
    }

    string ReadFile(string name, string baseDir)
    {
        string path = Path.Combine(baseDir, WorldList.SafeName(name));
        if (!File.Exists(path)) { log.AppendLine("Oh dear, couldn't open the file " + path + " :("); throw new Abort(); }
        return path;
    }

    void Run(string outFile, string baseDir)
    {
        var (_, lang) = Expect(Tok.Quoted);       // language, used by the engine's PrayManager only for lookups
        var (t, s) = NextToken();
        while (t != Tok.Eof)
        {
            if (t != Tok.Symbol) { Fail(t, s); }
            if (s == "inline")
            {
                log.AppendLine("Parsing inline chunk...");
                var (_, type) = Expect(Tok.Symbol);
                CheckType(type);
                var (_, name) = Expect(Tok.Quoted);
                log.AppendLine("Chunk is of type: " + type + " and is called " + name);
                var (_, file) = Expect(Tok.Quoted);
                string path = ReadFile(file, baseDir);
                log.AppendLine("The data for the inline chunk comes from " + WorldList.SafeName(file));
                AddChunk(outFile, type, name, File.ReadAllBytes(path));
                (t, s) = NextToken();
            }
            else if (s == "group")
            {
                log.AppendLine("Please wait, preparing StringIntGroup chunk...");   // live DS prints it before the type and name
                var (_, type) = Expect(Tok.Symbol);
                CheckType(type);
                var (_, name) = Expect(Tok.Quoted);
                log.AppendLine("Chunk is of type: " + type + " and is called " + name);
                var ints = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var strs = new SortedDictionary<string, string>(StringComparer.Ordinal);
                (t, s) = NextToken();
                while (t == Tok.Quoted)
                {
                    string tag = s;
                    (t, s) = NextToken();
                    if (t == Tok.Quoted)
                    {
                        if (strs.TryGetValue(tag, out var old)) log.AppendLine($"Warning, redefinition of {tag} from {old} to {s}");
                        strs[tag] = s;
                    }
                    else if (t == Tok.Number)
                    {
                        int v = int.TryParse(s, out var n) ? n : 0;
                        if (ints.TryGetValue(tag, out var old)) log.AppendLine($"Warning, redefinition of {tag} from {old} to {v}");
                        ints[tag] = v;
                    }
                    else if (t == Tok.Symbol)
                    {
                        if (s != "@") { log.AppendLine("The only valid symbol in this context is \"@\". Error on line " + line); throw new Abort(); }
                        var (_, file) = Expect(Tok.Quoted);
                        string content = Encoding.Latin1.GetString(File.ReadAllBytes(ReadFile(file, baseDir)));
                        if (strs.ContainsKey(tag)) log.AppendLine("Warning redefinition of file tag " + tag);
                        strs[tag] = content;
                    }
                    else { log.AppendLine("Expecting number,symbol or string. Error on line " + line); throw new Abort(); }
                    (t, s) = NextToken();
                }
                AddChunk(outFile, type, name, PrayFile.TagBlock(ints, strs));
            }
            else Fail(t, s);
        }
    }

    void CheckType(string type)
    {
        if (type.Length == 4) return;
        log.AppendLine("Expecting chunk symbol type. It was not four chars. Offending token was " + type + " on line " + line);
        log.AppendLine("PRAYBuilder aborting.");
        throw new Abort();
    }

    void Fail(Tok t, string s)
    {
        log.AppendLine($"Error on line {line}. Unexpected {TypeName(t)} ({s}).");
        log.AppendLine("PRAYBuilder aborting.");
        throw new Abort();
    }

    /// <summary>PrayManager::AddChunkToFile @00570BE0: duplicate names throw; "PRAY" starts a new file, an existing one must
    /// start with it and is appended to; header = type[4], name[128], stored size, size, flags 1; data zlib-compressed.</summary>
    void AddChunk(string outFile, string type, string name, byte[] data)
    {
        if (!names.Add(name)) { log.AppendLine("Chunk already exists in PrayManager: " + name); throw new Abort(); }
        bool exists = File.Exists(outFile);
        if (exists)
        {
            using var f = File.OpenRead(outFile);
            var head = new byte[4];
            if (f.Read(head) != 4 || Encoding.ASCII.GetString(head) != "PRAY")
            { log.AppendLine("File " + outFile + " is not a PRAY file"); throw new Abort(); }
        }
        PrayFile.Append(outFile, type, name, data);
    }
}
