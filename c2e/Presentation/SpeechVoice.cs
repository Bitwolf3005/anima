using System.Text;
using System.Text.Json;

namespace Anima.C2E.Presentation;

/// <summary>The engine's Voice (voice.obj): three 27-letter bit tables that pick one of 32 sounds for a letter
/// between its neighbours, and each sound's name and length.</summary>
public sealed class SpeechVoice
{
    const int Edge = 26;                                // ' ' and '.' index the tables' 27th entry
    readonly uint[] table = new uint[3 * 27];           // +4, +70, +DC
    readonly uint[] sound = new uint[32];               // +148, four characters, low byte first
    readonly int[] length = new int[32];                // +1C8

    /// <summary>Voice::ReadData(string) @004BD5E0: the tag's first string names the table tag (81 hex numbers), then
    /// 32 pairs of sound and delay. Null when a tag is missing.</summary>
    public static SpeechVoice? Load(IReadOnlyDictionary<string, List<string>> catalogue, string tag)
    {
        if (!catalogue.TryGetValue(tag, out var e) || e.Count < 65 || !catalogue.TryGetValue(e[0], out var t) || t.Count < 81)
            return null;
        var v = new SpeechVoice();
        for (int i = 0; i < 81; i++) uint.TryParse(t[i], System.Globalization.NumberStyles.HexNumber, null, out v.table[i]);
        for (int i = 0; i < 32; i++)
        {
            var s = e[1 + 2 * i];
            for (int k = 0; k < 4 && k < s.Length; k++) v.sound[i] |= (uint)(byte)s[k] << (8 * k);
            int.TryParse(e[2 + 2 * i], out v.length[i]);
        }
        return v;
    }

    /// <summary>Voice::ReadData(genus, gender, age) @004BDA60: the nearest tag "Genus Gender Age", trying younger ages,
    /// then the other gender, then lower genera; else "DefaultVoice". Returns the tag taken.</summary>
    public static string? Find(IReadOnlyDictionary<string, List<string>> catalogue, int genus, int sex, int age)
    {
        string[] genera = ["Norn", "Grendel", "Ettin", "Geat"];
        string[] ages = ["Embryo", "Baby", "Child", "Adolescent", "Youth", "Adult", "Old", "Senile"];
        string[] genders = (sex & 255) == 2 ? ["Female", "Male"] : ["Male", "Female"];
        for (int g = Math.Min(genus & 255, genera.Length); g > 0; g--)
            foreach (var gender in genders)
                for (int a = Math.Min(age & 255, ages.Length - 1); a >= 0; a--)
                {
                    var tag = $"{genera[g - 1]} {gender} {ages[a]}";
                    if (Load(catalogue, tag) != null) return tag;
                }
        return Load(catalogue, "DefaultVoice") != null ? "DefaultVoice" : null;
    }

    /// <summary>Voice::Read @004BE280: the voice a save carries (81 table words, 32 sound/delay pairs), or null for the
    /// constructor's empty one. The engine clears the first four sounds and names it "Lozenged".</summary>
    public static SpeechVoice? FromSave(JsonElement words)
    {
        if (words.ValueKind != JsonValueKind.Array || words.GetArrayLength() != 81 + 64) return null;
        var v = new SpeechVoice();
        bool empty = true;
        for (int i = 0; i < 81; i++) empty &= (v.table[i] = (uint)words[i].GetInt64()) == 0;
        for (int i = 0; i < 32; i++)
        {
            v.sound[i] = (uint)words[81 + 2 * i].GetInt64();
            v.length[i] = (int)words[82 + 2 * i].GetInt64();
            empty &= v.sound[i] == 0 && v.length[i] == 1;
            if (i < 4) v.sound[i] = 0;
        }
        return empty ? null : v;
    }

    /// <summary>Voice::Write @004BE210.</summary>
    public List<object?> ToSave() =>
        [.. table.Select(x => (object?)(int)x), .. Enumerable.Range(0, 64).Select(i => (object?)(i % 2 == 0 ? (int)sound[i / 2] : length[i / 2]))];

    /// <summary>Voice::BeginSentence @004BD0B0 and GetNextSyllable @004BD350: the sounds of a sentence with their
    /// delays from its start.</summary>
    public IEnumerable<(string Sound, int Delay)> Syllables(string text)
    {
        var b = new StringBuilder(".");
        char last = '\0';
        foreach (char ch in text)
        {
            char c = char.ToLowerInvariant(ch);
            if (c is >= 'a' and <= 'z' || c == ' ' && last is not ('\0' or ' ')) b.Append(last = c);
        }
        string s = b.Append('.').ToString();
        int at = 1, delay = 0;
        while (at < s.Length - 1)
        {
            int i = Pick(s[at - 1], s[at], s[at + 1]);
            int start = delay;
            delay += length[i];
            int was = at++;
            // three letters in a row from the one just said: the next is swallowed
            if (was + 1 < s.Length - 1 && char.IsAsciiLetter(s[was]) && char.IsAsciiLetter(s[was + 1]) && char.IsAsciiLetter(s[was + 2])) at++;
            if (sound[i] != 0) yield return (Name(sound[i]), start);
        }
    }

    /// <summary>Voice::GetSound @004BCFD0 and GetOutput @004BCF30.</summary>
    int Pick(char before, char letter, char after)
    {
        static int Index(char c) => c is ' ' or '.' ? Edge : c - 'a';
        int a = Index(before), b = Index(letter), c = Index(after);
        uint bits = table[a] & table[27 + b] & table[54 + c];
        if (b == Edge) bits &= 0xF;
        if (a == Edge) bits &= 0x7F0;
        if (c == Edge) bits &= 0x3F800;
        if (a < Edge && b < Edge && c < Edge) bits &= 0xFFFC0000;
        if (bits != 0)
        {
            for (int skip = (a + b + c) % System.Numerics.BitOperations.PopCount(bits); skip > 0; skip--) bits &= bits - 1;
            return System.Numerics.BitOperations.TrailingZeroCount(bits);
        }
        if (b == Edge) return (a + Edge + c) % 4;
        if (a == Edge) return (b + Edge + c) % 7 + 4;
        if (c == Edge) return (a + b + Edge) % 7 + 10;
        return (a + b + c) % 14 + 18;
    }

    static string Name(uint four) => new string([(char)(four & 255), (char)(four >> 8 & 255), (char)(four >> 16 & 255), (char)(four >> 24)]).TrimEnd('\0');
}
