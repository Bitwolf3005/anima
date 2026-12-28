using System.Collections.Generic;
using System.Text;

namespace Anima.C2E.Life.Faculties{
    public sealed partial class LinguisticFaculty
    {
        /// <summary>The start of LinguisticFaculty::HearSentence @0043AC40: lower case, the
        /// spaces at either end cut, one space added. Null: nothing left to hear. (The engine
        /// then means to squeeze double spaces, but it compares npos with 0 instead of the
        /// search result, so it never does.)</summary>
        public static string? PrepareHeard(string sentence, Quirks? q = null)
        {
            string s = LowerCase(sentence).Trim(' ');
            if (q != null && q.Fixed(Quirk.DoubleSpaceSqueeze))               // fixed: the squeeze runs
                while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length == 0 ? null : s + " ";
        }

        /// <summary>LinguisticFaculty::ParseAsLearnSentence @0043DD10: "learn &lt;list&gt;
        /// &lt;index&gt; &lt;words&gt;" (the creature hears the word) or "perfect ..." (it
        /// knows it at once). The creature then says the word as it now says it (no shout,
        /// after 1 update). List names: verb, noun, drive, qualifier, special, personal,
        /// nice_drive.</summary>
        public bool ParseAsLearnSentence(string s, SpeechCatalogue cat)
        {
            string[] t = s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (t.Length < 4 || (t[0] != "learn" && t[0] != "perfect")) return false;
            int list;
            switch (t[1])
            {
                case "noun": list = Nouns; break;
                case "verb": list = Verbs; break;
                case "drive": list = DriveWords; break;
                case "qualifier": list = Qualifiers; break;
                case "special": list = Specials; break;
                case "personal": list = Personal; break;
                case "nice_drive": list = NiceDrives; break;
                default: return false;
            }
            uint index = 0;
            foreach (char ch in t[2])
            {
                if (ch < '0' || ch > '9') return false;                 // isdigit
                index = unchecked((uint)(ch - '0') + index * 10);
            }
            if (index >= (uint)Words[list].Count) return false;
            var phrase = new StringBuilder(t[3]);
            for (int k = 4; k < t.Length; k++) phrase.Append(' ').Append(t[k]);
            Word w = Words[list][(int)index];
            if (t[0] == "perfect") SetWord(list, (int)index, phrase.ToString(), 0, true, cat);
            else w.HearWord(phrase.ToString(), cat);
            StackSentence(w.Spoken, false, 1, -1, -1);
            return true;
        }

        /// <summary>LinguisticFaculty::GetWordType @0043D5E0: which known word this is, said
        /// as the creature says it (<paramref name="exact"/>) or as it was learnt; failing
        /// that, another creature's name (list 7, its index in the creature collection). A
        /// personal word still "me" is not a name, the creature's own or another's.</summary>
        bool GetWordType(string word, IFacultyServices s, long self, SpeechCatalogue cat,
                         out bool exact, out int list, out int index)
        {
            exact = false; list = -1; index = -1;
            for (int l = 0; l < Words.Length; l++)
                for (int i = 0; i < Words[l].Count; i++)
                {
                    Word w = Words[l][i];
                    if (l == Personal && i == 0 && w.Platonic == cat.LearntPersonal) continue;
                    if (!KnownWord(l, i)) continue;
                    if (w.Spoken.Length != 0 && word == w.Spoken) { exact = true; list = l; index = i; return true; }
                    if (w.Platonic.Length != 0 && word == w.Platonic) { list = l; index = i; return true; }
                }
            long[] creatures = s.GetCreatureCollection();
            for (int k = 0; k < creatures.Length; k++)
            {
                long c = creatures[k];
                if (c == self || !(s.GetCreatureWordStrength(c, Personal, 0) > 0f)) continue;
                string platonic = s.GetCreaturePlatonicWord(c, Personal, 0);
                if (platonic == cat.LearntPersonal) continue;
                string spoken = s.GetCreatureWord(c, Personal, 0);
                if ((spoken.Length != 0 && word == spoken) || (platonic.Length != 0 && word == platonic))
                {
                    exact = true; list = 7; index = k; return true;
                }
            }
            return false;
        }

        /// <summary>LinguisticFaculty::ParseSentence @0043CD90 on a prepared sentence (see
        /// <see cref="PrepareHeard"/>). It looks for known words from each position: a word
        /// not known is tried with the words after it (for phrases like "hungry for fat"),
        /// and if none fits, the search moves on by one letter, not one word, so a word can
        /// be found inside another. Engine quirk: the phrase search starts at start + end + 1,
        /// where end is already a position in the sentence, so phrases are only found at the
        /// start. Words heard as learnt but not as the creature says them are practised
        /// (HearWord). If the speaker is a creature that knows the shouted verb or noun
        /// (<paramref name="verb"/>, <paramref name="noun"/>) better, the creature learns its
        /// way of saying it. "maybe" adds "1", "definitely" "2o" (a missing break).</summary>
        public bool ParseSentence(IFacultyServices s, long self, long from, string sentence,
                                  int verb, int noun, SpeechCatalogue cat, out ParsedSentence parsed,
                                  Quirks? q = null)
        {
            bool fixPhrase = q != null && q.Fixed(Quirk.PhraseSearchOffset);
            bool fixStep = q != null && q.Fixed(Quirk.UnknownWordLetterStep);
            var p = parsed = new ParsedSentence();
            var pattern = new StringBuilder();
            int[] slots = p.Slots;
            bool any = false;
            int len = sentence.Length;
            int start = 0;
            do
            {
                if (s.IsPointerAgent(from) && slots[3] == -1)
                {
                    Word look = Words[Specials][2];                        // "look" first: a look command
                    if (Substr(sentence, (uint)start, (uint)look.Spoken.Length) == look.Spoken
                        || Substr(sentence, (uint)start, (uint)look.Platonic.Length) == look.Platonic)
                        slots[3] = 2;
                }
                int end = 0, firstEnd = -1;
                if (FindSpace(sentence, start) == start) start++;
                while (true)
                {
                    // fixed: the next space after the current end, not at start + end + 1
                    int from1 = fixPhrase && end != 0 ? end + 1 : start + end + 1;
                    if (from1 < len) end = FindSpace(sentence, from1);
                    else end = len - 1;
                    if (firstEnd == -1) firstEnd = end;
                    string word = Substr(sentence, (uint)start, unchecked((uint)(end - start)));
                    if (GetWordType(word, s, self, cat, out bool exact, out int list, out int index))
                    {
                        if (slots[list] == -1 || list == 7)
                        {
                            slots[list] = index;
                            switch (list)
                            {
                                case Verbs: pattern.Append('v'); break;
                                case Nouns: pattern.Append('n'); break;
                                case DriveWords: pattern.Append('d'); slots[6] = index; break;
                                case Specials: pattern.Append(SpecialType(index, q)); break;
                                case Personal: pattern.Append('p'); break;
                                case NiceDrives: pattern.Append('z'); slots[2] = index; break;
                                case 7: pattern.Append('c'); break;
                            }
                        }
                        any = true;
                        if (!exact)
                        {
                            Word w = Words[list][index];
                            w.HearWord(w.Platonic, cat);
                        }
                        start = end + 1;
                        break;
                    }
                    if (end + 1 < len && end != -1) continue;
                    if (fixStep && firstEnd > start) start = firstEnd + 1;   // fixed: on to the next word
                    else start++;
                    break;
                }
            } while (start > 0 && (uint)(start + 1) < (uint)len);

            if (s.IsCreature(from))
            {
                LearnFrom(s, from, Verbs, verb, slots[0], cat);
                LearnFrom(s, from, Nouns, noun, slots[1], cat);
            }
            p.Pattern = pattern.ToString();
            return any;
        }

        static readonly HashSet<string>
            Good = new() { "pg", "gp", "g" }, Bad = new() { "pb", "bp", "b" },
            CommandAny = new() { "pv", "vnp", "1vnp", "2vnp", "pvn", "pvc", "1vcp", "2vcp" },
            CommandHand = new() { "vn", "vc", "v", "1vc", "2vc", "1vn", "2vn" },
            CommandCreature = new() { "vc", "pvc", "1vcp", "2vcp", "1vc", "2vc" },
            AskNeed = new() { "pd", "dp", "ph", "hp", "d", "h" }, AskNice = new() { "pz", "zp", "z" },
            AskKnowledge = new() { "cd", "d" }, AskOpinion = new() { "poc", "coc", "cop", "oc", "op" },
            OpinionOfHand = new() { "on", "nop", "noc", "con" }, OpinionOfHandDirect = new() { "on", "con", "nop" };
        static readonly float HeardStrength = 0.7f;                          // @005ACCE4, @005ACCE8

        /// <summary>LinguisticFaculty::HearSentence @0043AC40, which every stimulus calls first
        /// (SensoryFaculty::Stimulate). Not from itself or no one. A "learn" sentence teaches a
        /// word. A sentence with no known word teaches an object's name: said by an object
        /// (not the hand), or by a creature when it is the creature's own category name (compared
        /// without the added space); then stimulus 9.
        /// Otherwise the pattern of word types (in base word order) is answered: "p" wakes it
        /// and it looks at the speaker; "n" it says the noun; "c" it looks at that creature;
        /// yes/no from the hand are stimuli 40/42; commands set a verb and noun input (or,
        /// when the noun is not what it attends to, wait in <see cref="HeardVerb"/>), and a bad
        /// action against someone liked or a good one against someone disliked gets an
        /// opinion; questions get ExpressNeed, ExpressOpinion, or from a creature what it
        /// learnt about a drive while dreaming ("1vnc", Brain::GetKnowledge). "look" from the
        /// hand looks at what the hand touches, "what" gets SayWhatDoing. Then stimulus 10
        /// (hand) or 11 (creature). A creature asking about a drive is answered 3 times in 5,
        /// about an opinion 5 times in 7 (with urge 9, the hand's with 4); otherwise it stops there
        /// (no stimulus).</summary>
        public void HearSentence(IFacultyServices s, CreatureState me, LifeFaculty life, MotorFaculty motor,
                                 EngineState g, long from, string sentence, int verb, int noun)
        {
            if (from == 0 || s.IsGarbage(from) || sentence.Length == 0 || from == me.Self) return;
            string? heard = PrepareHeard(sentence, g.Quirks);
            if (heard == null) return;
            SpeechCatalogue cat = g.Speech;
            if (ParseAsLearnSentence(heard, cat)) return;

            if (!ParseSentence(s, me.Self, from, heard, verb, noun, cat, out ParsedSentence parsed, g.Quirks))
            {
                bool teach;
                if (s.IsCreature(from))
                    teach = heard.Substring(0, heard.Length - 1)                // @0043AF0A: substr(0, size-1)
                            == s.GetCategoryName(s.GetCategoryIdOfAgent(from));
                else teach = !s.IsPointerAgent(from);
                if (teach)
                {
                    int c = s.GetCategoryIdOfAgent(from);
                    if (c >= 0 && c < Words[Nouns].Count)
                    {
                        Word w = Words[Nouns][c];
                        w.HearWord(heard.Substring(0, heard.Length - 1), cat);
                        StackSentence(w.Spoken, false, 4, -1, -1);
                    }
                }
                s.StimulateFrom(from, 9);
                return;
            }

            string pat = cat.TranslateToBase(parsed.Pattern);
            int[] sl = parsed.Slots;
            int nounOut = -1, verbOut = -1;
            float nounStr = HeardStrength, verbStr = HeardStrength;
            // SensoryFaculty::PayAttentionToCreature(int) @00445730: the collection's k-th handle, no bounds check
            long Coll(int k) => s.GetCreatureCollection()[k];

            if (pat == "p")
            {
                if (s.IsPointerAgent(from)) nounOut = s.GetCategoryIdOfAgent(from);
                else if (s.IsCreature(from)) nounOut = s.PayAttentionToCreature(from);
                if (life.State == LifeState.Asleep || life.State == LifeState.Dreaming) s.SetWhetherAsleep(false);
            }
            else if (pat == "n")
            {
                nounOut = sl[1];
                Word w = Words[Nouns][sl[1]];
                if (!s.IsCreature(from) || s.IsPointerAgent(from) || w.Spoken != w.Platonic
                    || sl[1] == motor.LastAttention)
                    StackSentence(w.Spoken, false, 4, -1, -1);
            }
            else if (pat == "c")
            {
                sl[1] = s.PayAttentionToCreature(Coll(sl[7]));
                nounOut = sl[1];
            }
            else if (Good.Contains(pat) && s.IsPointerAgent(from)) s.StimulateFrom(from, 0x28);
            else if (Bad.Contains(pat) && s.IsPointerAgent(from)) s.StimulateFrom(from, 0x2A);
            else if (CommandAny.Contains(pat) || (CommandHand.Contains(pat) && s.IsPointerAgent(from)))
            {
                long target = 0;
                if (CommandCreature.Contains(pat))
                {
                    sl[1] = s.PayAttentionToCreature(Coll(sl[7]));
                    target = Coll(sl[7]);
                    nounOut = sl[1];
                }
                else if (sl[1] == s.GetCategoryIdOfAgent(s.GetPointer())) { target = s.GetPointer(); nounOut = sl[1]; }
                else if (sl[1] == -1)
                {
                    if (!s.IsPointerAgent(from) || sl[3] != 2) nounOut = motor.LastAttention;
                }
                else nounOut = sl[1];

                // told to do a bad thing to someone it likes, or a good thing to someone it doesn't
                bool hasTarget = target != 0 && !s.IsGarbage(target);
                if (hasTarget && (s.GetGenus(me.Self) != 2 || g.Quirks.Fixed(Quirk.GrendelSkipBadAction))
                    && System.Array.IndexOf(cat.BadActionScripts, sl[0]) >= 0)
                {
                    s.GetOpinionOfCreature(target, out float like, out _);
                    if (like > Opinion) s.ExpressOpinion(target, 4);
                }
                if ((hasTarget || !g.Quirks.Fixed(Quirk.GoodActionNoTarget))
                    && System.Array.IndexOf(cat.GoodActionScripts, sl[0]) >= 0)
                {
                    s.GetOpinionOfCreature(target, out float like, out _);
                    if (like < -Opinion) s.ExpressOpinion(target, 4);
                }
                verbOut = Genetics.Expression.NeuronOfScriptOffset(sl[0]);
                verbStr = nounStr = pat.Contains('1') ? 0.3f : pat.Contains('2') ? 1.1f : 0.9f;
            }
            else if (AskNeed.Contains(pat) && s.IsPointerAgent(from)) s.ExpressNeed(sl[2], 4);
            else if (AskNice.Contains(pat) && s.IsPointerAgent(from)) s.ExpressNeed(sl[6], 4);
            else if (AskKnowledge.Contains(pat) && s.IsCreature(from))
            {
                if (5 % ((g.Next15() * 5 >> 15) + 1) == 0) return;          // 2 in 5: no answer
                Brain.Knowledge kn = s.GetKnowledge(sl[2]);
                if (kn.AttentionWinner == -1 || kn.DecisionWinner == -1 || !(kn.DecisionState > 0.001)) return;
                var outp = new StringBuilder();
                foreach (char ch in cat.TranslateToLocal("1vnc"))
                    switch (ch)
                    {
                        case '1': case '2':
                            if (kn.DecisionState < 0.05) outp.Append(SpokenWithSpace(Specials, 9));        // "maybe"
                            else if (!(kn.DecisionState <= 0.8)) outp.Append(SpokenWithSpace(Specials, 10)); // "definitely"
                            break;
                        case 'c':
                            if (s.GetCreaturePlatonicWord(from, Personal, 0) != cat.LearntPersonal)
                                outp.Append(s.GetCreatureWord(from, Personal, 0)).Append(' ');
                            break;
                        case 'n': outp.Append(SpokenWithSpace(Nouns, kn.AttentionWinner)); break;
                        case 'v': outp.Append(SpokenWithSpace(Verbs, MotorFaculty.ScriptMappings[kn.DecisionWinner])); break;
                    }
                if (outp.Length == 0) throw new System.InvalidOperationException("HearSentence: empty answer (the engine appends 4 GB here)");
                StackSentence(DropLast(outp), true, 9, -1, -1);
            }
            else if (AskOpinion.Contains(pat) && (s.IsCreature(from) || s.IsPointerAgent(from))
                     && !(s.IsCreature(from) && g.Quirks.Fixed(Quirk.LikeReplyLoop)))   // fixed: creatures only state opinions, no reply
            {
                if (s.IsCreature(from) && 7 % ((g.Next15() * 7 >> 15) + 1) == 0) return;  // 2 in 7: no answer
                int urge = s.IsCreature(from) ? 9 : 4;                       // @0043C276 (seen live)
                if (sl[7] == -1) { s.ExpressOpinion(from, urge); nounOut = sl[1]; }
                else
                {
                    s.ExpressOpinion(Coll(sl[7]), urge);
                    sl[1] = s.PayAttentionToCreature(Coll(sl[7]));
                    nounOut = sl[1];
                }
            }
            else if (OpinionOfHand.Contains(pat) && sl[1] == s.GetCategoryIdOfAgent(s.GetPointer())
                     && (s.IsCreature(from) || s.IsPointerAgent(from)))
            {
                if (s.IsCreature(from) && 7 % ((g.Next15() * 7 >> 15) + 1) == 0) return;
                if (OpinionOfHandDirect.Contains(pat)) { s.ExpressOpinion(s.GetPointer(), 4); nounOut = sl[1]; }
                else
                {
                    s.ExpressOpinion(Coll(sl[7]), 4);
                    sl[1] = s.PayAttentionToCreature(Coll(sl[7]));
                    nounOut = sl[1];
                }
            }

            if (s.IsPointerAgent(from))
            {
                if (sl[3] == 2)                                               // "look"
                {
                    long touched = s.PointerIsTouching();
                    bool valid = touched != 0 && !s.IsGarbage(touched);
                    if (nounOut == -1)
                        nounOut = valid ? s.PayAttentionToAgent(touched) : s.GetCategoryIdOfAgent(s.GetPointer());
                    else if (valid && s.GetCategoryIdOfAgent(touched) == nounOut && s.GetKnownAgent(nounOut) != touched)
                        s.PayAttentionToAgent(touched);
                }
                else if (sl[3] == 3) s.SayWhatDoing(4);                       // "what"
            }
            if (s.IsPointerAgent(from)) s.StimulateFrom(from, 10);
            else if (s.IsCreature(from)) s.StimulateFrom(from, 11);

            if (nounOut != -1) nounStr *= Words[Nouns][nounOut].Strength;
            if (verbOut != -1)                                                // engine quirk: by neuron, not script
                verbStr *= Words[Verbs][g.Quirks.Fixed(Quirk.VerbStrengthByNeuron) ? sl[0] : verbOut].Strength;
            if (nounOut != -1)
            {
                if (verbOut != -1 && nounOut != motor.LastAttention)
                {
                    HeardVerb = verbOut; HeardNoun = nounOut;                 // said when it attends to it
                    HeardVerbStrength = verbStr; HeardNounStrength = nounStr;
                    verbOut = -1;
                }
                s.SetInput("noun", nounOut, nounStr);
            }
            if (verbOut != -1) s.SetInput("verb", verbOut, verbStr);
        }

        void LearnFrom(IFacultyServices s, long from, int list, int i, int heard, SpeechCatalogue cat)
        {
            if (i == -1 || i == heard) return;
            if (s.GetCreatureWordStrength(from, list, i) > Words[list][i].Strength)
                Words[list][i].HearWord(s.GetCreatureWord(from, list, i), cat);
        }

        /// <summary>A special word's letter in a pattern: yes g, no b, happy and ill h,
        /// like/dislike/love/hate o, maybe 1, definitely 2o; look and what none.</summary>
        static string SpecialType(int i, Quirks? q)
        {
            if (i == 10 && q != null && q.Fixed(Quirk.DefinitelyFallthrough)) return "2";
            switch (i)
            {
                case 0: return "g";
                case 1: return "b";
                case 4: case 11: return "h";
                case 5: case 6: case 7: case 8: return "o";
                case 9: return "1";
                case 10: return "2o";
                default: return "";
            }
        }

        // std::string::find_first_of(" ", pos): -1 (npos) if none
        static int FindSpace(string s, int pos) => pos >= s.Length ? -1 : s.IndexOf(' ', pos);

        // std::string::substr(pos, n): n is cut to what is left
        static string Substr(string s, uint pos, uint n)
        {
            uint left = (uint)s.Length - pos;
            return s.Substring((int)pos, (int)(n < left ? n : left));
        }
    }
}
