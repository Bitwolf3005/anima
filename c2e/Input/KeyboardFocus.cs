
namespace Anima.C2E.Input;

/// <summary>The keyboard focus: InputManager::SetTranslatedCharTarget's target, at most one entry text part in the world,
/// and the keys and characters App::HandleInput hands it between ticks. The pointer's clicks (C2EWorld.Hand.cs UiButtons), FCUS
/// and the host's keyboard (C2EWorld.KeyInput) come here.</summary>
public sealed class KeyboardFocus(C2EWorld w)
{
    (int W, int H)[] Glyphs(TextPart t) => w.Files!.Sprite(t.Font).Select(x => (x.W, x.H)).ToArray();

    /// <summary>InputManager::SetTranslatedCharTarget @0055F830 (FCUS, a click on an entry part): the keyboard focus, at
    /// most one entry part in the world; null clears it. LoseFocus/GainFocus only redraw and move the cursor image.</summary>
    public void Set(TextPart? t)
    {
        if (w.Scripting == null) return;
        foreach (var a in w.Agents)
            if (a.Scripted && a.Script != null)
                foreach (var p in a.Parts.Values) if (p.Text != null) p.Text.Focused = false;
        if (t != null) t.Focused = true;
    }

    /// <summary>The focused entry part and its agent (none: null).</summary>
    internal (Agent A, ImagePart P, TextPart T)? Entry()
    {
        if (w.Scripting == null) return null;
        foreach (var a in w.Agents)
            if (a.Scripted && a.Script != null && !a.Garbage)
                foreach (var p in a.Parts.Values)
                    if (p.Text is { Entry: true, Focused: true } t) return (a, p, t);
        return null;
    }

    /// <summary>App::HandleInput @0054F970, event 1 (key down, a Windows virtual-key code) → the focused entry part's
    /// UIText::RawKey (TextPart.RawKey). The debug keys (with DebugKeyNow) are not ported. Between ticks. Returns whether
    /// a focused part took it.</summary>
    public bool KeyDown(int vk)
    {
        if (Entry() is not var (_, p, t)) return false;
        var (pw, ph) = w.Hits.PartSize(p);
        return t.RawKey(vk, pw, ph, Glyphs(t));
    }

    /// <summary>App::HandleInput @0054F970, event 0x40 (a translated character) → the focused entry part's
    /// UIText::SendChar (TextPart.SendChar); Enter with a message &gt; 0 writes it from and to the part's agent (P1 P2 0,
    /// no delay). <paramref name="clipboard"/> is the host's text for Ctrl+V. Between ticks.</summary>
    public bool TypeChar(int c, string? clipboard = null)
    {
        if (Entry() is not var (a, p, t)) return false;
        var (pw, ph) = w.Hits.PartSize(p);
        var r = t.SendChar(c, pw, ph, Glyphs(t), clipboard);
        if (r == TextPart.CharResult.SendMessage)
            w.Scripting!.Message(a, a, t.Message, EngineValue.Zero, EngineValue.Zero, 0);
        return r != TextPart.CharResult.None;
    }
}
