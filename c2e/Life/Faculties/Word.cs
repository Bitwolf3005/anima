using System;

namespace Anima.C2E.Life.Faculties{
    /// <summary>A word the creature knows (Vocab, 0x24 bytes): the word itself as it was
    /// learnt (+0, "platonic"), how this creature says it (+10), and how well it knows it
    /// (+20, 0..1).</summary>
    public sealed class Word
    {
        public string Platonic = "", Spoken = "";
        public float Strength;

        // Vocab constants @005ACC34..40
        internal static readonly float Reasonable = 0.31f, Fluent = 0.8f, Learn = 0.14f, Forget = 0.1f;

        public Word Clone() => new Word { Platonic = Platonic, Spoken = Spoken, Strength = Strength };

        /// <summary>Vocab::InitBabyWord @00434D50: both forms are the baby word, not known.</summary>
        public void InitBabyWord(string w) { Platonic = w; Spoken = w; Strength = 0f; }

        /// <summary>Vocab::InitWord @00434FD0: a word set from outside (CAOS VOCB, a name, a
        /// "learn" sentence). Learnt words are known at once; others start with a strength
        /// by life stage and are said as well as that allows (a baby keeps its baby word).</summary>
        public void InitWord(string w, int stage, bool learnt, SpeechCatalogue cat)
        {
            Platonic = w;
            if (learnt) { Strength = 1f; Spoken = w; return; }
            float f = 0f;
            if (stage != 0) f = (float)((double)(stage == 1 ? Reasonable : Fluent) - Learn);
            Strength = f;
            if (f >= Fluent) Spoken = w;
            else if (f >= Reasonable) ReasonablyGoodInfantSpeak(cat);
            else if (f > 0f) ReallyTerribleInfantSpeak(cat);
        }

        /// <summary>Vocab::HearWord @00435980: the creature hears <paramref name="heard"/>
        /// used for this word. The same word: it knows it better, and says it better. A
        /// different one: it knows it less, and once it has forgotten it, the new one replaces
        /// it.</summary>
        public void HearWord(string heard, SpeechCatalogue cat)
        {
            if (heard == Platonic)
            {
                float f = (float)((double)Strength + Learn);
                if ((double)Strength + Learn > 1.0) f = 1f;
                Strength = f;
                if (f >= Fluent) Spoken = Platonic;
                else if (f >= Reasonable) ReasonablyGoodInfantSpeak(cat);
            }
            else
            {
                float f = (float)((double)Strength - Forget);
                if ((double)Strength - Forget < 0.0) f = 0f;
                Strength = f;
            }
            if (Strength > 0f) return;
            Platonic = heard;
            ReallyTerribleInfantSpeak(cat);
            Strength = Learn;
        }

        /// <summary>Vocab::DoReallyTerribleInfantSpeak @00435290: up to the first vowel
        /// (or, if the word starts with one, the first consonant), doubled if that is short.
        /// (Before s46 the two were swapped: same result unless the word starts with a character
        /// in neither list.)</summary>
        public void ReallyTerribleInfantSpeak(SpeechCatalogue cat)
        {
            string w = Platonic;
            uint consonant = FindFirstOf(w, cat.Consonants);
            uint n = FindFirstOf(w, cat.Vowels);
            if (n == 0) n = consonant;
            n = unchecked(n + 1);
            string s = Resize(w, n);
            if ((w.Length > 5 && s.Length < 5) || s.Length < 3)
            {
                s += w;
                s = Resize(s, unchecked(n * 2));
            }
            Spoken = s;
        }

        /// <summary>Vocab::DoReasonablyGoodInfantSpeak @00435740: the first conversion pair
        /// whose "from" occurs in the word replaces it, once.</summary>
        public void ReasonablyGoodInfantSpeak(SpeechCatalogue cat)
        {
            string s = Platonic;
            Spoken = s;
            string[] ch = cat.ConvertChunks;
            for (int k = 0; k + 1 < ch.Length; k += 2)
            {
                string from = ch[k], to = ch[k + 1];
                int p = s.IndexOf(from, StringComparison.Ordinal);
                if (p < 0) continue;
                Spoken = s.Substring(0, p) + to + s.Substring(p + from.Length);
                return;
            }
        }

        // std::string::find_first_of, npos = 0xFFFFFFFF
        static uint FindFirstOf(string s, string set)
        {
            for (int i = 0; i < s.Length; i++) if (set.IndexOf(s[i]) >= 0) return (uint)i;
            return 0xFFFFFFFFu;
        }

        // std::string::resize: pads with '\0'
        static string Resize(string s, uint n) =>
            n <= (uint)s.Length ? s.Substring(0, (int)n) : s + new string('\0', (int)(n - (uint)s.Length));
    }
}
