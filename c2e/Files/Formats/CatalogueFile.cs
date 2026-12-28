using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Anima.C2E.Files;

/// <summary>
/// The English catalogue files of a Catalogue folder, as READ sees them: each TAG or ARRAY name maps to the
/// quoted strings after it. Which files the engine picks for a language is not decoded: this takes every
/// file without a language suffix (<c>-de</c>, <c>-fr</c>, ...) plus <c>-en</c>, in name order, and a later
/// tag of the same name replaces the earlier one (ARRAY OVERRIDE).
/// </summary>
public static class CatalogueFile
{
    static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
    static readonly Regex Head = new("^(?:TAG|ARRAY)\\s+(?:OVERRIDE\\s+)?\"([^\"]+)\"", RegexOptions.Compiled);
    static readonly Regex Lang = new("-[a-z]{2}$", RegexOptions.Compiled);

    public static Dictionary<string, List<string>> Load(string dir)
    {
        var tags = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var f in Directory.GetFiles(dir, "*.catalogue").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string stem = Path.GetFileNameWithoutExtension(f);
            if (Lang.IsMatch(stem) && !stem.EndsWith("-en")) continue;
            ReadFile(f, tags);
        }
        return tags;
    }

    /// <summary>One file's tags into <paramref name="tags"/>, replacing those of the same name.</summary>
    public static void ReadFile(string path, Dictionary<string, List<string>> tags)
    {
        List<string>? cur = null;
        foreach (string raw in File.ReadAllLines(path, Latin1))
        {
            string line = raw.Trim();
            var h = Head.Match(line);
            if (h.Success) { cur = tags[h.Groups[1].Value] = new List<string>(); continue; }
            if (cur != null && line.StartsWith("\"") && Unquote(line) is { } s) cur.Add(s);
        }
    }

    /// <summary>A quoted string token as SimpleLexer::GetToken @005434D0 reads it: escapes \" \' \0 \\ \n \r \t;
    /// any other escape or a line end before the closing quote is the lexer's error token (null here; DS then
    /// fails the file with CLE0008, not modelled).</summary>
    static string? Unquote(string line)
    {
        var sb = new StringBuilder();
        for (int i = 1; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"') return sb.ToString();
            if (c != '\\') { sb.Append(c); continue; }
            if (++i >= line.Length) return null;
            switch (line[i])
            {
                case '"': sb.Append('"'); break;
                case '\'': sb.Append('\''); break;
                case '0': sb.Append('\0'); break;
                case '\\': sb.Append('\\'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                default: return null;
            }
        }
        return null;
    }
}
