using System.Text;
using System.Text.Json;

namespace Anima.C2E.Presentation;

/// <summary>The agents' voices (VOIC, VOIS, a creature's speech): the catalogue's voice tags, loaded once, and the
/// sentence an agent speaks as delayed sound effects. Cut out of <see cref="C2EWorld"/>.</summary>
public sealed class Voices(C2EWorld w)
{
    readonly Dictionary<string, SpeechVoice?> loaded = [];

    /// <summary>The C2E save data an agent was loaded with (JSON, "" none), set by the layer that imports C2E saves.</summary>
    public Func<Agent, string>? Kept;

    SpeechVoice? Tagged(string tag)
    {
        if (loaded.TryGetValue(tag, out var v)) return v;
        return loaded[tag] = w.Files?.Catalogue is { } c ? SpeechVoice.Load(c, tag) : null;
    }

    /// <summary>The voice an agent carries: one chosen here (VOIC, VOIS, a creature's first words), else its DS
    /// save's; null for none.</summary>
    public SpeechVoice? Of(Agent a)
    {
        if (a.VoiceName.Length > 0 && a.VoiceName != Lozenged) return Tagged(a.VoiceName);
        var kept = Kept?.Invoke(a);
        if (string.IsNullOrEmpty(kept)) return null;
        using var doc = JsonDocument.Parse(kept);
        return doc.RootElement.TryGetProperty("voice", out var words) ? SpeechVoice.FromSave(words) : null;
    }

    const string Lozenged = "Lozenged";

    /// <summary>VOIS's r-value: the voice's name.</summary>
    public string NameOf(Agent a) => a.VoiceName.Length > 0 ? a.VoiceName : Of(a) != null ? Lozenged : "";

    /// <summary>VOIS: an unknown tag leaves the voice as it was.</summary>
    public void Set(Agent a, string tag)
    {
        if (Tagged(tag) != null) a.VoiceName = tag;
    }

    /// <summary>VOIC, and a creature's voice for its age. False when the catalogue has none.</summary>
    public bool Set(Agent a, int genus, int sex, int age)
    {
        if (w.Files?.Catalogue is not { } c || SpeechVoice.Find(c, genus, sex, age) is not { } tag) return false;
        a.VoiceName = tag;
        return true;
    }

    /// <summary>The syllables of Agent::SpeakSentence @0048C2F0 (and of a creature's Say), as delayed effects.</summary>
    public void Speak(Agent a, string text)
    {
        if (Of(a) is not { } v) return;
        foreach (var (sound, delay) in v.Syllables(text)) w.Sounds.SoundEffect(a, sound, delay);
    }
}
