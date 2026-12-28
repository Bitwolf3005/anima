using System.Text.Json;

namespace Anima.Terrarium;

/// <summary>
/// `terrarium text SAVE`: every saved text part's layout (UITextPart lines/pages, FindLineStarts @004B59D0) against
/// ours: its raw text (+0x58) through TextPart.SetText with its attributes, font and bitmap size must give the saved
/// shown text, lines and pages (PTXT). Prints a summary and the first mismatches.
/// </summary>
sealed class TextCheck() : Command("text", "saved text part layouts vs TextPart")
{
    public override int Run(string[] args)
    {
        var saves = new List<string>();
        if (Options().Args("SAVE", "a DS save or world folder", saves).Parse(args) is int code) return code;
        string images = InstallDirs.For(GameInstall.InstallDir())[InstallDirs.Images];
        var fonts = new Dictionary<string, (int W, int H)[]>();
        (int W, int H)[] Font(string name)
        {
            if (fonts.TryGetValue(name, out var g)) return g;
            string p = Path.Combine(images, name + ".s16");
            return fonts[name] = File.Exists(p) ? SpriteFile.Read(File.ReadAllBytes(p)).frames.Select(f => (f.W, f.H)).ToArray() : [];
        }
        string sp = Directory.Exists(saves[0]) ? Path.Combine(saves[0], SaveImport.SaveFileName) : saves[0];
        using var doc = JsonDocument.Parse(SaveExport.State(SaveFile.Load(sp), sp).ToJsonString());
        int n = 0, ok = 0, nonEmpty = 0, shown = 0, stale = 0;
        foreach (var a in doc.RootElement.GetProperty("agents").EnumerateArray())
        {
            if (!a.TryGetProperty("parts", out var parts)) continue;
            foreach (var p in parts.EnumerateArray())
            {
                if (!p.TryGetProperty("text", out var t)) continue;
                n++;
                string raw = t.GetProperty("raw_text").GetString() ?? "";
                if (raw.Length > 0) nonEmpty++;
                var tp = new TextPart { Format = t.GetProperty("attributes").EnumerateArray().Select(x => unchecked((int)x.GetInt64())).ToArray(),
                                        Font = t.GetProperty("font").GetString() ?? "" };
                tp.SetText(raw, p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32(), Font(tp.Font));
                string lines = string.Join(" ", t.GetProperty("lines").EnumerateArray().Select(l => $"{l[0]},{l[1]},{unchecked((int)l[2].GetInt64())}"));
                string pages = string.Join(" ", t.GetProperty("pages").EnumerateArray().Select(g => $"{g[0]},{g[1]}"));
                string ours = string.Join(" ", tp.Lines.Select(l => $"{l.Start},{l.End},{l.Y}"));
                string ourPages = string.Join(" ", tp.Pages.Select(g => $"{g.First},{g.End}"));
                bool textOk = tp.Text == t.GetProperty("text").GetString();
                if (textOk && lines == ours && pages == ourPages) { ok++; continue; }
                // FRMT doesn't relayout: a part laid out with the ctor's attributes, then FRMT'd, keeps the old layout
                var d = new TextPart { Font = tp.Font };
                d.SetText(raw, p.GetProperty("w").GetInt32(), p.GetProperty("h").GetInt32(), Font(tp.Font));
                if (textOk && lines == string.Join(" ", d.Lines.Select(l => $"{l.Start},{l.End},{l.Y}"))
                           && pages == string.Join(" ", d.Pages.Select(g => $"{g.First},{g.End}"))) { ok++; stale++; continue; }
                if (++shown > 5) continue;
                Console.WriteLine($"MISMATCH part {p.GetProperty("n")} of {(a.TryGetProperty("unid", out var u) ? u.ToString() : "?")} font {tp.Font} {p.GetProperty("w")}x{p.GetProperty("h")} raw {JsonSerializer.Serialize(raw)}");
                if (!textOk) Console.WriteLine($"  text DS {JsonSerializer.Serialize(t.GetProperty("text").GetString())} ours {JsonSerializer.Serialize(tp.Text)}");
                Console.WriteLine($"  lines DS {lines}\n        ours {ours}\n  pages DS {pages} ours {ourPages}");
            }
        }
        Console.WriteLine($"text parts {n} (non-empty {nonEmpty}): {ok} match ({stale} laid out before a FRMT), {n - ok} differ");
        return ok == n ? 0 : 1;
    }
}
