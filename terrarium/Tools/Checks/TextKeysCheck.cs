using System.Text.Json;

namespace Anima.Terrarium;

sealed class TextKeysCheck() : Command("textkeys", "entry part keys vs the disassembly")
{
    /// <summary>`terrarium textkeys`: the entry part's keyboard (UIText::RawKey @004B6E40, SendChar @004B7350,
    /// InsertSingleChar @004B7080) on DS's WhiteOnTransparentChars font, each step against what the
    /// disassembly says. Only checks the translation; DS itself is not driven.</summary>
    public override int Run(string[] args)
    {
        if (Options().Parse(args) is int code) return code;
        string p = Path.Combine(InstallDirs.For(GameInstall.InstallDir())[InstallDirs.Images], "WhiteOnTransparentChars.s16");
        var g = SpriteFile.Read(File.ReadAllBytes(p)).frames.Select(f => (f.W, f.H)).ToArray();
        int bad = 0, n = 0;
        void Is(string what, TextPart t, string text, int cursor)
        {
            n++;
            if (t.Text == text && t.Cursor == cursor) return;
            bad++;
            Console.WriteLine($"FAIL {what}: text {JsonSerializer.Serialize(t.Text)} cursor {t.Cursor}, want {JsonSerializer.Serialize(text)} {cursor}");
        }
        const int W = 200, H = 100;
        var t = new TextPart { Font = "WhiteOnTransparentChars", Entry = true, Message = -1 };
        t.SetText("", W, H, g);
        Is("empty", t, "", 0);
        foreach (char c in "abc") t.SendChar(c, W, H, g);
        Is("type abc", t, "abc", 3);
        Is("right at end refused", t, "abc", t.RawKey(0x27, W, H, g) ? -1 : 3);
        t.RawKey(0x25, W, H, g); t.RawKey(0x25, W, H, g);
        Is("left x2", t, "abc", 1);
        t.SendChar('X', W, H, g);
        Is("insert X", t, "aXbc", 2);
        t.SendChar(8, W, H, g);
        Is("backspace", t, "abc", 1);
        t.RawKey(0x2E, W, H, g);
        Is("delete", t, "ac", 1);
        t.RawKey(0x25, W, H, g);
        Is("backspace at 0 refused", t, "ac", t.SendChar(8, W, H, g) == TextPart.CharResult.None ? 0 : -1);
        Is("control char refused", t, "ac", t.SendChar(1, W, H, g) == TextPart.CharResult.None ? 0 : -1);
        t.RawKey(0x28, W, H, g);
        Is("down on the last line → end", t, "ac", 2);
        t.SendChar(0xD, W, H, g);
        Is("enter, message -1 → newline", t, "ac\n", 3);
        t.SendChar('d', W, H, g);
        Is("second line", t, "ac\nd", 4);
        t.RawKey(0x26, W, H, g);
        Is("up → previous line's start", t, "ac\nd", 0);
        t.RawKey(0x28, W, H, g);
        Is("down → next line's start", t, "ac\nd", 3);
        t.SendChar(0x16, W, H, g, "x\ty");
        Is("paste, tab → 4 spaces", t, "ac\nx    yd", 9);
        var m = new TextPart { Font = t.Font, Entry = true, Message = 1000 };
        m.SetText("hi", W, H, g);
        Is("enter, message 1000 → send", m, "hi", m.SendChar(0xD, W, H, g) == TextPart.CharResult.SendMessage ? 2 : -1);
        var z = new TextPart { Font = t.Font, Entry = true, Message = 0 };
        z.SetText("hi", W, H, g);
        Is("enter, message 0 → nothing", z, "hi", z.SendChar(0xD, W, H, g) == TextPart.CharResult.None ? 2 : -1);
        // a one-line box: a newline would make a second page, so it is refused and the text put back
        int h1 = 30;                                     // 28-36: one line fits, two don't (38 up)
        var s = new TextPart { Font = t.Font, Entry = true, Message = -1 };
        s.SetText("ab", W, h1, g);
        Is($"one-line box ({W}x{h1}) takes ab", s, "ab", s.Pages.Count == 1 ? 2 : -1);
        Is("newline needing a 2nd page refused", s, "ab", s.SendChar(0xD, W, h1, g) == TextPart.CharResult.None ? 2 : -1);
        Console.WriteLine($"textkeys: {n - bad}/{n} pass");
        return bad == 0 ? 0 : 1;
    }
}
