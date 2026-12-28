using System;

namespace Anima.C2E.Life.Faculties{
    /// <summary>
    /// The catalogue data speech uses (the engine reads it from the global catalogue). One per
    /// world, on <see cref="EngineState.Speech"/>. <see cref="English"/> holds the values
    /// shipped with Docking Station (Norn.catalogue, vocab constructs.catalogue, Brain.catalogue,
    /// Docking Station.catalogue); a host may replace any of them, for another language for
    /// example.
    /// </summary>
    public sealed class SpeechCatalogue
    {
        /// <summary>Index 0: "Default Speak" (any other genus); 1-4: "Default Norn Speak",
        /// "Default Grendel Speak", "Default Ettin Speak", "Default Geat Speak": 4 sets of 7
        /// baby words, one per word list (LinguisticFaculty::Init picks a set per word at
        /// random). Docking Station has no "Default Geat Speak" or "Default Speak".</summary>
        public string[]?[] DefaultSpeak = { null, NornSpeak, GrendelSpeak, EttinSpeak, null };
        /// <summary>"Learnt Personals" 0: what list 5 word 0 is once learnt ("me").</summary>
        public string LearntPersonal = "me";
        /// <summary>"vocab_convert_chunks": pairs (from, to) for reasonably good infant speech.</summary>
        public string[] ConvertChunks =
        {
            "ph", "f", "ss", "s", "sh", "th", "s", "th", "th", "d", "j", "d", "r", "w", "ion", "un",
            "in", "im", "nn", "n", "rr", "r", "ea", "ee", "ai", "ay", "v", "w", "ck", "k", "ng", "nk",
            "oa", "ow", "or", "aw",
        };
        /// <summary>"vocab_vowels" and "vocab_consonants" (really terrible infant speech).</summary>
        public string Vowels = "aeiouAEIOU";
        public string Consonants = "bcdfghjklmnpqrstvwxyzBCDFGHJKLMNPQRSTVWXYZ";
        /// <summary>"Base Syntax" and "Localised Syntax": sentence patterns ("pvn", "pqd",
        /// "poc") in English and in the local language. Without both, patterns stay as they
        /// are (no shipped catalogue has them).</summary>
        public string[]? BaseSyntax, LocalisedSyntax;
        /// <summary>"Bad Action Script" and "Good Action Script" (script numbers): the actions
        /// a newly met friend or foe primes in the comb lobe.</summary>
        public int[] BadActionScripts = { 13 }, GoodActionScripts = { 1, 2 };
        /// <summary>For CAOS VOCB (LinguisticFaculty::LearnVocab): "Creature Actions",
        /// "Creature Drives", "Learnt Specials", "Learnt Qualifiers", "Learnt Nice Drives"; the
        /// nouns are the category names ("Agent Categories") and the hand's name.</summary>
        public string[] Actions =
        {
            "look", "push", "pull", "deactivate", "approach", "retreat", "get", "drop", "express",
            "rest", "left", "right", "eat", "hit", "up", "down", "exit",
        };
        public string[] Drives =
        {
            "hurt", "hungry for protein", "hungry for starch", "hungry for fat", "cold", "hot",
            "tired", "sleepy", "lonely", "crowded", "scared", "bored", "angry", "friendly",
            "homesick", "low down", "high up", "trapped", "trapped", "patient",
        };
        public string[] Specials =
        {
            "yes", "no", "look", "what", "happy", "like", "dislike", "love", "hate", "maybe",
            "definitely", "ill",
        };
        public string[] Qualifiers = { "quite", "really", "very", "extremely", "intensely" };
        public string[] NiceDrives =
        {
            "well", "full", "full", "full", "cosy", "snug", "alert", "awake", "content", "serene",
            "safe", "excited", "peaceful", "quiet", "secure", "tranquil", "calm", "gentle", "still",
            "relaxed",
        };
        public string[] CategoryNames =
        {
            "self", "hand", "door", "seed", "plant", "weed", "leaf", "flower", "fruit", "manky",
            "detritus", "food", "button", "bug", "pest", "critter", "beast", "nest", "animal egg",
            "weather", "bad", "toy", "incubator", "dispenser", "tool", "potion", "elevator",
            "teleporter", "machinery", "creature egg", "norn home", "grendel home", "ettin home",
            "gadget", "portal", "vehicle", "norn", "grendel", "ettin", "something",
        };

        static readonly string[] NornSpeak =
        {
            "goo", "dis", "gaa", "ba", "vre", "em", "gaa",
            "foo", "dat", "oogh", "coo", "rly", "me", "oogh",
            "flib", "bab", "bibble", "flub", "exmly", "eem", "bibble",
            "doo", "daa", "boop", "na", "i", "bub", "boop",
        };
        static readonly string[] GrendelSpeak =
        {
            "grah", "narg", "graaaah", "grish", "g", "grndl", "graaaah",
            "beh", "buh", "bleh", "bih", "bu", "beh", "bleh",
            "urg", "arg", "oogle", "nug", "n", "ung", "oogle",
            "urrh", "bilp", "narg", "flabber", "flr", "fig", "narg",
        };
        static readonly string[] EttinSpeak =
        {
            "hoo", "dus", "gaa", "du", "vre", "er", "gaa",
            "foo", "dut", "oogh", "coo", "rle", "me", "oogh",
            "flub", "bub", "bibble", "fleb", "exmly", "eem", "bibble",
            "doo", "daa", "buup", "nu", "u", "etn", "buup",
        };

        public static SpeechCatalogue English => new SpeechCatalogue();

        /// <summary>The baby-word table for a genus (LinguisticFaculty::Init @00437840).</summary>
        public string[] DefaultSpeakFor(int genus)
        {
            string[]? t = DefaultSpeak[genus >= 1 && genus <= 4 ? genus : 0];
            return t ?? throw new InvalidOperationException($"no default speak for genus {genus} in the catalogue");
        }

        /// <summary>LinguisticFaculty::TranslateToLocal @0043E8A0: a base pattern in the local
        /// language's word order.</summary>
        public string TranslateToLocal(string pattern) => Translate(pattern, BaseSyntax, LocalisedSyntax);
        /// <summary>LinguisticFaculty::TranslateToBase @0043E440.</summary>
        public string TranslateToBase(string pattern) => Translate(pattern, LocalisedSyntax, BaseSyntax);

        static string Translate(string s, string[]? from, string[]? to)
        {
            if (from == null || to == null) return s;
            int i = Array.IndexOf(from, s);
            return i >= 0 && i < to.Length ? to[i] : s;
        }
    }
}
