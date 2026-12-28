namespace Anima.C2E.Presentation;

/// <summary>
/// A UITextPart's saved state (UITextPart::Write @004B6160): TextAttributes (+0x68..+0x80, FRMT's 7 ints:
/// left/top/right/bottom margin, line and character spacing, justification), the shown text (+0x28, format codes
/// stripped), the font sprite (+0x38), the line and page layout (+0x84, +0x94), the current page (+0xA4) and the
/// SetText input (+0x58). PTXT/NPGS/PAGE work on it. Only UIFixedText (PAT: FIXD) makes one; PAT: TEXT is unported.
/// Left out on purpose: ConvertDullText @004B30E0, the easter-egg quote table (fillMap @004AE840) for a text in double quotes
/// (a hit draws RandQD1); the tint CharStyles (display only).
/// </summary>
public sealed class TextPart
{
    /// <summary>A line: characters [Start, End) of <see cref="Text"/>, drawn at Y.</summary>
    public readonly record struct Line(int Start, int End, int Y);
    /// <summary>A page: lines [First, End).</summary>
    public readonly record struct Page(int First, int End);

    public int[] Format = [8, 8, 8, 8, 0, 0, 0];        // UITextPart ctor @004B6890
    public string Font = "";
    public string Text = "", RawText = "";
    public List<Line> Lines = [];
    public List<Page> Pages = [];
    public int CurrentPage;
    /// <summary>A UIText (PAT: TEXT, part flag +0x1C bit 8, which FCUS tests); only from an imported C2E save (PAT: TEXT is
    /// unported, its cursor too).</summary>
    public bool Entry;
    /// <summary>This part is InputManager +0x40, the keyboard focus (FCUS); at most one in the world. Saved per part like
    /// TranslatedCharTarget::SaveFocusState @0055F890 (focus == this).</summary>
    public bool Focused;
    /// <summary>UIText +0xB0, the entry cursor's character index: 0 from the ctor @004B65B0, the text's length after
    /// UIText::SetText @004B8450. Saved (UIText::Write @004B86F0, after the message and the cursor image).</summary>
    public int Cursor;
    /// <summary>UIText +0xB4, PAT: TEXT's message: Enter sends it (&gt; 0), or types a newline (-1), or does nothing. Saved
    /// (UIText::Write).</summary>
    public int Message;

    int Top => Format[1];
    int LineSpacing => Format[4];

    /// <summary>UIFixedText::SetText @004B8BB0 (PTXT): profanity filter, ConvertDullText (left out), ParseFormattingCodes,
    /// page 0, Draw (whose FindLineStarts lays the text out). <paramref name="w"/>/<paramref name="h"/> are the part's
    /// current bitmap size (ClonedEntityImage +0x200/+0x204, SetCurrentBitmap @005774F0); <paramref name="glyphs"/> the font
    /// sprite's frame sizes.
    /// An entry part (<see cref="Entry"/>) takes UIText::SetText @004B8450 instead: no profanity filter, page 0, the
    /// cursor at the end of the shown text.</summary>
    public void SetText(string s, int w, int h, (int W, int H)[] glyphs)
    {
        ParseFormattingCodes(Entry ? s : ProfanityFilter(s));
        CurrentPage = 0;
        if (Entry) Cursor = Text.Length;
        FindLineStarts(w, h, glyphs);
    }

    /// <summary>UITextPart::SetCurrentPage @004B6120 (PAGE): relayout, then a page inside the page count is taken.</summary>
    public void SetCurrentPage(int p, int w, int h, (int W, int H)[] glyphs)
    {
        FindLineStarts(w, h, glyphs);
        if (p >= 0 && (uint)p < (uint)Pages.Count) CurrentPage = p;
    }

    /// <summary>UITextPart::GetPageCount @004B60E0 (NPGS): relayout, then the page count.</summary>
    public int PageCount(int w, int h, (int W, int H)[] glyphs)
    {
        FindLineStarts(w, h, glyphs);
        return Pages.Count;
    }

    /// <summary>ProfanityFilter::Filter @0053EF40: its one word (ctor @0053E9F0) is found in a lower-cased copy, again and
    /// again until gone (SingleFilter @0053F040), and replaced by GetReplacement's "kisspop" (@0053EC90), capitalised when
    /// the first letter was upper case, all upper case when the first two were.</summary>
    static string ProfanityFilter(string s)
    {
        const string word = "fuck", repl = "kisspop";
        for (int at; (at = Lower(s).IndexOf(word, StringComparison.Ordinal)) >= 0;)
        {
            bool u0 = char.IsAsciiLetterUpper(s[at]), u1 = at + 1 < s.Length && char.IsAsciiLetterUpper(s[at + 1]);
            string r = !u0 ? repl : u1 ? repl.ToUpperInvariant() : "K" + repl[1..];
            s = s[..at] + r + s[(at + word.Length)..];
        }
        return s;
    }

    static string Lower(string s) => string.Create(s.Length, s, (d, src) => { for (int i = 0; i < d.Length; i++) d[i] = char.IsAsciiLetterUpper(src[i]) ? (char)(src[i] | 0x20) : src[i]; });

    /// <summary>UITextPart::ParseFormattingCodes @004B7E00: keeps the input (+0x58); the shown text (+0x28) drops
    /// &lt;tint r g b rot swap&gt; tags (their CharStyle is display only) and keeps any other tag as &lt;tag&gt;; a '&lt;'
    /// inside a tag flushes "&lt;" + tag so far; an unclosed tag at the end is kept as "&lt;" + tag; a '&gt;' outside one is
    /// kept.</summary>
    void ParseFormattingCodes(string s)
    {
        RawText = s;
        var o = new System.Text.StringBuilder();
        var tag = new System.Text.StringBuilder();
        bool inTag = false;
        foreach (char c in s)
        {
            if (c == '>')
            {
                if (inTag)
                {
                    inTag = false;
                    string t = tag.ToString();
                    // istream >> string: the first whitespace-delimited word
                    string word = t.Split([' ', '\t', '\n', '\r', '\v', '\f'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                    if (word != "tint") o.Append('<').Append(t).Append('>');
                }
                else o.Append('>');
                tag.Clear();
            }
            else if (c == '<')
            {
                if (inTag) o.Append('<').Append(tag);
                inTag = true;
                tag.Clear();
            }
            else if (inTag) tag.Append(c);
            else o.Append(c);
        }
        if (inTag) o.Append('<').Append(tag);
        Text = o.ToString();
    }

    /// <summary>Sprite::MeasureString @00489CF0: the summed widths and the tallest height of the font frames (byte - 0x20;
    /// bytes below 0x20 are skipped, past the gallery's end Gallery::GetBitmapWidth gives frame 0; no font: 0, 0).</summary>
    static (int w, int h) Measure(string s, (int W, int H)[] g)
    {
        int w = 0, h = 0;
        if (g.Length == 0) return (0, 0);
        foreach (char c in s)
        {
            int i = (c & 0xFF) - 0x20;
            if (i < 0) continue;
            var f = i < g.Length ? g[i] : g[0];
            w += f.W;
            if (h < f.H) h = f.H;
        }
        return (w, h);
    }

    static (int w, int h) MeasureAt(string s, int i, (int W, int H)[] g) => Measure(i < s.Length ? s.Substring(i, 1) : "", g);

    /// <summary>UITextPartHelperCanBreak @004B5970: a space, last in the text or not followed by '!', '?' or ':'.</summary>
    static bool CanBreak(string s, int i)
    {
        if (i >= s.Length || s[i] != ' ') return false;
        if (s.Length <= i + 1) return true;
        char n = s[i + 1];
        return n != '!' && n != '?' && n != ':';
    }

    /// <summary>UITextPart::FindLineStarts @004B59D0: lines by width (word wrap at a breakable space, else mid-word) and
    /// at '\n', pages by height; the line height is a space's. Justification bit 0x10 → InverseLines.</summary>
    void FindLineStarts(int imgW, int imgH, (int W, int H)[] g)
    {
        Lines.Clear(); Pages.Clear();
        string s = Text;
        int lineH = Measure(" ", g).h;
        int bottom = imgH - Format[3] - lineH, maxW = imgW - Format[2] - Format[0];
        int y = Top, width = 0, pageFirst = 0, start = 0, i = 0;
        for (; i < s.Length; i++)
        {
            if (s[i] == '\n')
            {
                Lines.Add(new(start, i, y));
                y += LineSpacing + lineH;
                start = i + 1;
                width = 0;
            }
            else
            {
                width += MeasureAt(s, i, g).w;
                if (maxW < width)
                {
                    int b = i;
                    while (start < b && !CanBreak(s, b)) b--;
                    if (b == start) b = i;
                    Lines.Add(new(start, b, y));
                    i = b;
                    while (i < s.Length && s[i] == ' ') i++;
                    y += LineSpacing + lineH;
                    start = i;
                    width = MeasureAt(s, i, g).w;
                }
            }
            if (bottom <= y)
            {
                Pages.Add(new(pageFirst, Lines.Count));
                pageFirst = Lines.Count;
                y = Top;
            }
        }
        Lines.Add(new(start, i, y));
        Pages.Add(new(pageFirst, Lines.Count));
        if ((Format[6] & 0x10) != 0) InverseLines(bottom, lineH);
    }

    /// <summary>UITextPart::InverseLines @004B5E30: lays the lines out bottom up from the last one, each page starting at
    /// <paramref name="bottom"/>; the pages rebuilt to match.</summary>
    void InverseLines(int bottom, int lineH)
    {
        if (Lines.Count == 0) return;
        Pages.Clear();
        int end = Lines.Count, y = bottom;
        for (int i = Lines.Count - 1; i >= 0; i--)
        {
            Lines[i] = Lines[i] with { Y = y };
            y -= LineSpacing + lineH;
            if (y < Top)
            {
                y = bottom;
                Pages.Insert(0, new(i, end));
                end = i;
            }
        }
        if (end > 0) Pages.Insert(0, new(0, end));
    }

    /// <summary>UITextPart::Draw @004B8E80 (display only): ClonedEntityImage::Clear (Bitmap::ResetCanvas, back
    /// to the part's frame), FindLineStarts, then the current page's lines through DrawString. x: left margin; justify
    /// &amp;3 == 1 right: w - right - lineW - 1; == 2 centre: (left - right + w) / 2 - lineW / 2. y: the line's Y plus, for
    /// justify &amp;0xC == 4 (bottom), (h - bottom - top) - lines * " "'s height, == 8 (middle) half that.
    /// Sprite::DrawString @00489860: no line when y + glyph 0's width reaches the bitmap height (sic, width), a line stops
    /// at the first glyph past the bitmap's width; glyph byte - 0x20, advance by its width (character spacing unused).
    /// Returns the drawn lines as (x, y, text), each cut to the glyphs DrawString draws. Not ported: the tint CharStyles,
    /// UIText's cursor.</summary>
    public List<(int X, int Y, string S)> DrawLines(int w, int h, (int W, int H)[] g)
    {
        var o = new List<(int, int, string)>();
        if (g.Length == 0) return o;
        var t = new TextPart { Format = Format, Text = Text };    // laid out on a copy: drawing leaves the saved state alone
        t.FindLineStarts(w, h, g);
        if (CurrentPage < 0 || CurrentPage >= t.Pages.Count) return o;
        var (Lines, pg) = (t.Lines, t.Pages[CurrentPage]);
        int just = Format[6], dy = 0;
        if ((just & 0xC) != 0)
        {
            int room = h - Format[3] - Format[1], used = (pg.End - pg.First) * Measure(" ", g).h;
            if ((just & 0xC) == 4) dy = room - used;
            if ((just & 0xC) == 8) dy = (room - used) / 2;
        }
        for (int i = pg.First; i < pg.End; i++)
        {
            var l = Lines[i];
            string s = Text.Substring(l.Start, Math.Max(0, Math.Min(l.End, Text.Length) - l.Start));
            int lw = Measure(s, g).w, x = Format[0];
            if ((just & 3) == 1) x = w - Format[2] - lw - 1;
            else if ((just & 3) == 2) x = (x - Format[2] + w) / 2 - lw / 2;
            int y = l.Y + dy;
            if ((uint)(g[0].W + y) >= (uint)h) continue;
            int cx = x, n = 0;
            for (; n < s.Length; n++)
            {
                int k = (s[n] & 0xFF) - 0x20;
                if (k < 0) continue;
                int gw = k < g.Length ? g[k].W : g[0].W;
                if ((uint)w < (uint)(gw + cx) || k >= g.Length) break;     // past the gallery: GetBitmap null, stop
                cx += gw;
            }
            o.Add((x, y, s[..n]));
        }
        return o;
    }

    /// <summary>Where a focused entry part's cursor sprite sits, relative to the part's image (display only).
    /// UIText::GainFocus @004B86A0 → MakeCursor @004B7A70: an EntityImage of "cursor", frames 0-11 looping, one plane
    /// above the part (SussPlane @004B57E0); LoseFocus deletes it. MoveCursor @004B7C20: the line from FindLineCursorIn
    /// @004B7BE0 (first line of the current page with Start &lt;= cursor &lt;= End, else the page's last), w = the width of
    /// that line's text up to the cursor; x = left margin, right-justified bitmap width - right - w (no -1, unlike Draw),
    /// centred (bitmap width - right + left) / 2 - w / 2; minus 3 while the cursor is inside the line (&lt;= End);
    /// then (x + w + 1, line Y). No vertical justification. Null when not a focused entry part or the page has no lines.</summary>
    public (int X, int Y)? CursorAt(int w, int h, (int W, int H)[] g)
    {
        if (!Entry || !Focused || g.Length == 0) return null;
        var t = new TextPart { Format = Format, Text = Text };
        t.FindLineStarts(w, h, g);
        if (CurrentPage < 0 || CurrentPage >= t.Pages.Count) return null;
        var pg = t.Pages[CurrentPage];
        if (pg.End <= pg.First) return null;
        int i = pg.First;
        while (i < pg.End && !(t.Lines[i].Start <= Cursor && Cursor <= t.Lines[i].End)) i++;
        if (i >= pg.End) i--;
        var l = t.Lines[i];
        int a = Math.Clamp(l.Start, 0, Text.Length), n = Math.Clamp(Cursor - l.Start, 0, Text.Length - a);
        int cw = Measure(Text.Substring(a, n), g).w, x = Format[0];
        if ((Format[6] & 3) == 1) x = w - Format[2] - cw;
        else if ((Format[6] & 3) == 2) x = (w - Format[2] + Format[0]) / 2 - cw / 2;
        if (Cursor <= l.End) x -= 3;
        return (x + cw + 1, l.Y);
    }

    /// <summary>UIText::FindLineCursorIn @004B7BE0 on the stored layout: the first line of the current page with
    /// Start &lt;= cursor &lt;= End, else the page's last; -1 without lines.</summary>
    int LineOfCursor()
    {
        if (CurrentPage < 0 || CurrentPage >= Pages.Count) return Lines.Count - 1;
        var pg = Pages[CurrentPage];
        if (pg.End <= pg.First) return Lines.Count - 1;
        int i = pg.First;
        while (i < pg.End && !(Lines[i].Start <= Cursor && Cursor <= Lines[i].End)) i++;
        return i >= pg.End ? pg.End - 1 : i;
    }

    /// <summary>UIText::RawKey @004B6E40 (a key down, InputManager event 1, Windows virtual-key code): left 0x25 / right
    /// 0x27 move the cursor one character inside the text; up 0x26 to the previous line's start (0 on the first line),
    /// down 0x28 to the next line's start (the text's end on the last); delete 0x2E removes the character at the cursor.
    /// Then UITextPart::Draw (relayout) and MoveCursor. False for any other key or when nothing moves.</summary>
    public bool RawKey(int key, int w, int h, (int W, int H)[] g)
    {
        switch (key)
        {
            case 0x25: if (Cursor < 1) return false; Cursor--; break;
            case 0x27: if ((uint)Cursor >= (uint)Text.Length) return false; Cursor++; break;
            case 0x26: { int l = LineOfCursor(); Cursor = l < 1 ? 0 : Lines[l - 1].Start; break; }
            case 0x28: { int l = LineOfCursor(); Cursor = (uint)l < (uint)(Lines.Count - 1) ? Lines[l + 1].Start : Text.Length; break; }
            case 0x2E:
                if (Text.Length == 0 || (uint)Cursor >= (uint)Text.Length) return false;
                Text = Text.Remove(Cursor, 1);
                break;
            default: return false;
        }
        FindLineStarts(w, h, g);
        return true;
    }

    /// <summary>What <see cref="SendChar"/> asks of its caller.</summary>
    public enum CharResult { None, Changed, SendMessage }

    /// <summary>UIText::SendChar @004B7350 (a translated character, InputManager event 0x40): 0x20..0xFF types it
    /// (<see cref="InsertSingleChar"/>); backspace 8 removes the character before the cursor; Enter 0xD sends
    /// <see cref="Message"/> when &gt; 0 (World::WriteMessage from and to the part's agent, P1 P2 0, no delay: the
    /// caller's), types a newline when -1, else nothing; 0x16 (Ctrl+V) pastes (<see cref="Paste"/>, the caller passes
    /// the clipboard). Not ported: 3 (Ctrl+C) copies the text of the entry part under the pointer, or this one's, to the
    /// host clipboard (InputManager::SendTextToClipboard). Then Draw (relayout) and MoveCursor.</summary>
    public CharResult SendChar(int c, int w, int h, (int W, int H)[] g, string? clipboard = null)
    {
        if (c >= 0x20 && c <= 0xFF) return InsertSingleChar((char)c, w, h, g) ? CharResult.Changed : CharResult.None;
        switch (c)
        {
            case 8:
                if (Text.Length == 0 || Cursor < 1) return CharResult.None;
                Text = Text.Remove(Cursor - 1, 1);
                Cursor--;
                break;
            case 0xD:
                if (Message > 0) { FindLineStarts(w, h, g); return CharResult.SendMessage; }
                if (Message != -1) return CharResult.None;
                return InsertSingleChar('\n', w, h, g) ? CharResult.Changed : CharResult.None;
            case 0x16:
                Paste(clipboard ?? "", w, h, g);
                break;
            default: return CharResult.None;
        }
        FindLineStarts(w, h, g);
        return CharResult.Changed;
    }

    /// <summary>SendChar's 0x16: each byte of the clipboard text that is &gt;= 0x20 or a newline goes through
    /// InsertSingleChar until one is refused; a tab types four spaces.</summary>
    void Paste(string s, int w, int h, (int W, int H)[] g)
    {
        foreach (char ch in s)
        {
            char c = (char)(ch & 0xFF);
            if ((c > 0x1F || c == '\n') && !InsertSingleChar(c, w, h, g)) break;
            if (c == '\t') for (int k = 0; k < 4; k++) InsertSingleChar(' ', w, h, g);
        }
    }

    /// <summary>UIText::InsertSingleChar @004B7080: below 0x20 only a newline. A character whose font frame is more than
    /// 4 high (MeasureString's second result; assumed the height), or a newline, goes in at the cursor (appended at
    /// the end); FindLineStarts; with fewer than 2 pages the cursor moves past it, else the text is put back and it
    /// is refused.</summary>
    bool InsertSingleChar(char c, int w, int h, (int W, int H)[] g)
    {
        if (c < 0x20 && c != '\n') return false;
        if (!(Measure(c.ToString(), g).h > 4 || c == '\n')) return false;
        string old = Text;
        Text = (uint)Cursor < (uint)Text.Length ? Text.Insert(Cursor, c.ToString()) : Text + c;
        FindLineStarts(w, h, g);
        if (Pages.Count < 2) { Cursor++; return true; }
        Text = old;                                      // no relayout: the refused text's lines stay until the next Draw
        return false;
    }

    public void Write(BinaryWriter o)
    {
        foreach (int v in Format) o.Write(v);
        o.Write(Font); o.Write(Text); o.Write(RawText); o.Write(CurrentPage); o.Write(Entry); o.Write(Focused); o.Write(Cursor); o.Write(Message);
        o.Write(Lines.Count); foreach (var l in Lines) { o.Write(l.Start); o.Write(l.End); o.Write(l.Y); }
        o.Write(Pages.Count); foreach (var p in Pages) { o.Write(p.First); o.Write(p.End); }
    }

    public static TextPart Read(BinaryReader i)
    {
        var t = new TextPart { Format = Enumerable.Range(0, 7).Select(_ => i.ReadInt32()).ToArray() };
        t.Font = i.ReadString(); t.Text = i.ReadString(); t.RawText = i.ReadString(); t.CurrentPage = i.ReadInt32();
        t.Entry = i.ReadBoolean(); t.Focused = i.ReadBoolean(); t.Cursor = i.ReadInt32(); t.Message = i.ReadInt32();
        for (int n = i.ReadInt32(); n > 0; n--) t.Lines.Add(new(i.ReadInt32(), i.ReadInt32(), i.ReadInt32()));
        for (int n = i.ReadInt32(); n > 0; n--) t.Pages.Add(new(i.ReadInt32(), i.ReadInt32()));
        return t;
    }
}
