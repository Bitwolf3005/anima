using System.Collections.Generic;
using System.Text;

namespace Anima.C2E.Life.Faculties{
    /// <summary>LinguisticFaculty: heard commands reach the brain; remarks are built, queued
    /// and spoken (LinguisticFaculty.obj).</summary>
    public sealed partial class LinguisticFaculty : IFaculty
    {
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.Services, c.Life, c.Motor, c.Engine);

        static readonly float SayActivity = 0.7f;   // @005ACC20
        const double SayNeed = 0.5;                 // @005AC1A4
        static readonly float SayNeedNear = 0.4f;   // @005ACD20

        public const int Verbs = 0, Nouns = 1, DriveWords = 2, Specials = 3, Qualifiers = 4,
                         Personal = 5, NiceDrives = 6;
        /// <summary>The size of each word list (LinguisticFaculty::LinguisticFaculty
        /// @004372E0): 14 verbs, a noun per agent category, 20 drives, 12 specials, 5
        /// qualifiers, 1 personal word (the creature itself), 20 "nice" drives.</summary>
        public static readonly int[] ListSizes = { 14, SensoryFaculty.NumCategories, 20, 12, 5, 1, 20 };

        public bool Active = true;
        /// <summary>+14: the last command heard (verb -1 = none).</summary>
        public int HeardVerb = -1, HeardNoun = -1;
        public float HeardVerbStrength, HeardNounStrength;
        /// <summary>+24: the voice is loaded; +28: for this life stage (LinguisticFaculty::Say).</summary>
        public bool VoiceLoaded;
        public int VoiceStage = -1;
        /// <summary>+2C: verbs, nouns, drives, specials, qualifiers, personal, nice drives.</summary>
        public readonly List<Word>[] Words = new List<Word>[7];
        /// <summary>+3C: sentences waiting to be spoken, front first.</summary>
        public readonly LinkedList<Sentence> Queue = new LinkedList<Sentence>();
        /// <summary>+6C: updates until the next queued sentence is spoken.</summary>
        public int Countdown;

        public LinguisticFaculty()
        {
            for (int l = 0; l < Words.Length; l++)
            {
                Words[l] = new List<Word>();
                for (int i = 0; i < ListSizes[l]; i++) Words[l].Add(new Word());
            }
        }

        /// <summary>LinguisticFaculty::Init @00437840 (when the creature is made): every word
        /// is a baby word of the genus, one of four sets drawn at random for each.</summary>
        public void Init(int genus, EngineState g)
        {
            string[] speak = g.Speech.DefaultSpeakFor(genus);
            for (int l = 0; l < Words.Length; l++)
                foreach (Word w in Words[l])
                {
                    int set = (int)(((g.Next15() << 2) >> 15) & 3);
                    w.InitBabyWord(speak[set * 7 + l]);
                }
        }

        /// <summary>LinguisticFaculty::GetWord @00437BC0: how the creature says it.</summary>
        public string GetWord(int list, int i) => Words[list][i].Spoken;
        /// <summary>LinguisticFaculty::GetPlatonicWord @00437D70: the word as learnt.</summary>
        public string GetPlatonicWord(int list, int i) => Words[list][i].Platonic;
        public float GetWordStrength(int list, int i) => Words[list][i].Strength;   // @00437D20
        public void ClearWordStrength(int list, int i) => Words[list][i].Strength = 0f;
        /// <summary>LinguisticFaculty::KnownWord @00437ED0.</summary>
        public bool KnownWord(int list, int i) => Words[list][i].Strength > 0f;

        /// <summary>LinguisticFaculty::SetWord @00437B20 (CAOS HIST NAME, a learn sentence,
        /// the hand's name): the word, lower case, at the creature's life stage.</summary>
        public void SetWord(int list, int i, string word, int stage, bool learnt, SpeechCatalogue cat) =>
            Words[list][i].InitWord(LowerCase(word), stage, learnt, cat);

        /// <summary>LinguisticFaculty::LearnVocab @00437F10 (CAOS VOCB): every word known,
        /// except that a personal word already learnt stays.</summary>
        public void LearnVocab(int pointerCategory, string pointerName, SpeechCatalogue cat)
        {
            void Set(int list, int i, string w) => Words[list][i].InitWord(LowerCase(w), 0, true, cat);
            for (int i = 0; i < Words[Verbs].Count; i++) Set(Verbs, i, cat.Actions[i]);
            for (int i = 0; i < Words[Nouns].Count; i++)
                Set(Nouns, i, i == pointerCategory ? pointerName : cat.CategoryNames[i]);
            for (int i = 0; i < Words[DriveWords].Count; i++) Set(DriveWords, i, cat.Drives[i]);
            for (int i = 0; i < Words[Specials].Count; i++) Set(Specials, i, cat.Specials[i]);
            for (int i = 0; i < Words[Qualifiers].Count; i++) Set(Qualifiers, i, cat.Qualifiers[i]);
            for (int i = 0; i < Words[Personal].Count; i++)
                if (Words[Personal][i].Strength == 0f) Set(Personal, i, cat.LearntPersonal);
            for (int i = 0; i < Words[NiceDrives].Count; i++) Set(NiceDrives, i, cat.NiceDrives[i]);
        }

        static string LowerCase(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char c in s) b.Append(c >= 'A' && c <= 'Z' ? (char)(c + 32) : c);
            return b.ToString();
        }

        /// <summary>LinguisticFaculty::Update @00438BD0.</summary>
        public void Update(IFacultyServices s, LifeFaculty life, MotorFaculty motor, EngineState g)
        {
            if (life.State != LifeState.Alive && life.State != LifeState.Zombie) return;
            if (HeardVerb != -1 && HeardNoun == motor.LastAttention)
            {
                // the command was about what the creature is looking at
                s.SetInput("verb", HeardVerb, HeardVerbStrength);
                s.SetInput("noun", HeardNoun, HeardNounStrength);
                HeardVerb = HeardNoun = -1;                       // GetNullCommand
                HeardVerbStrength = HeardNounStrength = 0f;
            }
            if (Queue.Count == 0)
            {
                if ((unchecked((uint)g.Next15() * 0x79u) & 0xFFFF8000u) != 0) return;  // 271 in 32768
                double p = (float)(((g.Next15() * 0x10001) >> 15) * (double)Brain.SVRule.RandScale);
                long h = s.GetNearestCreatureOrPointer();
                if ((p > SayActivity && h != 0) || (p > SayNeed && h == 0)) s.SayWhatDoing(6);
                else if ((p > SayNeedNear && h != 0) || h == 0) s.ExpressNeed(-1, 4);
                else s.ExpressOpinion(h, 4);
                return;
            }
            int countdown = Countdown;
            Countdown = countdown - 1;
            if (countdown != 0) return;
            Sentence front = Queue.First!.Value;
            s.Say(front.Text);
            if (front.Shout) s.Shout(front.Text, front.A, front.B);
            Queue.RemoveFirst();
            if (Queue.Count > 0) Countdown = Queue.First!.Value.Delay;
        }

        // ------------------------------------------------------------------------------------
        // building remarks
        // ------------------------------------------------------------------------------------

        static readonly float Ill = 0.2f, IllScale = 1.25f, Need = 0.25f, NiceScale = 4f;   // @005ACD30, 2C, @005ACC14, @005ACD28
        static readonly float NeedScale = 1.3333334f;                                     // @005ACD24
        static readonly float Opinion = 0.1f, StrongOpinion = 0.7f;                       // @005ACD3C, @005ACC20

        /// <summary>LinguisticFaculty::StackSentence @0043A530: at most 4 waiting; the first
        /// sets the countdown.</summary>
        public void StackSentence(string text, bool shout, int delay, int a, int b)
        {
            if (Queue.Count > 3) return;
            if (Queue.Count == 0) Countdown = delay;
            Queue.AddLast(new Sentence { Text = text, Shout = shout, Delay = delay, A = a, B = b });
        }

        /// <summary>DoesThisScriptRequireAnItObject @00406220.</summary>
        public static bool ScriptNeedsIt(int decision) =>
            decision == 1 || decision == 2 || decision == 3 || decision == 4 || decision == 5
            || decision == 12 || decision == 13 || decision == 6;

        string SpokenWithSpace(int list, int i) => Words[list][i].Spoken + " ";

        /// <summary>The creature's own name, said: "p" in a pattern. While its personal word
        /// is not the learnt one ("me"), saying it is practice (HearWord).</summary>
        void SayPersonal(StringBuilder outp, bool replace, SpeechCatalogue cat)
        {
            if (replace) outp.Clear();
            outp.Append(SpokenWithSpace(Personal, 0));
            Word me = Words[Personal][0];
            if (me.Platonic != cat.LearntPersonal) me.HearWord(me.Platonic, cat);
        }

        static string DropLast(StringBuilder b) => b.ToString(0, b.Length - 1);

        /// <summary>LinguisticFaculty::SayWhatDoing @00438EF0 ("pvn": "[me] push ball"): the
        /// decision, and what it is about when the action needs an object. The urge is not
        /// used; the remark waits 4 updates.</summary>
        public void SayWhatDoing(IFacultyServices s, MotorFaculty motor, EngineState g)
        {
            int decision = motor.Decision;
            if (decision < 0 || (uint)decision >= (uint)Words[Verbs].Count) return;
            SpeechCatalogue cat = g.Speech;
            string pattern = cat.TranslateToLocal("pvn");
            var outp = new StringBuilder();
            int noun = -1;
            foreach (char ch in pattern)
            {
                if (ch == 'n')
                {
                    if (!ScriptNeedsIt(decision)) continue;
                    noun = motor.LastAttention;
                    if (noun < 0) continue;                            // (unsigned check: never)
                    outp.Append(SpokenWithSpace(Nouns, noun));
                }
                else if (ch == 'p')
                {
                    if ((((g.Next15()) * 3) & 0xFFFF8000u) != 0) continue;   // one in three
                    SayPersonal(outp, replace: true, cat);
                }
                else if (ch == 'v')
                    outp.Append(SpokenWithSpace(Verbs, decision));
            }
            StackSentence(DropLast(outp), true, 4, decision, noun);
        }

        /// <summary>LinguisticFaculty::GetQualifier @0043E280: "quite" .. "intensely" for
        /// 0..1 (nothing below 1/5).</summary>
        string GetQualifier(float x)
        {
            int k = (int)((double)Words[Qualifiers].Count * x);         // __ftol truncates
            return k > 0 ? SpokenWithSpace(Qualifiers, k - 1) : "";
        }

        /// <summary>LinguisticFaculty::ExpressNeed @00439400 ("pqd": "[me] very hungry for
        /// fat"). Drive -1 is the highest. Feeling ill (one of chemicals 82-89 above 0.2) comes
        /// first; a need below 0.25 is said as its "nice" word, or "happy" for the highest.</summary>
        public void ExpressNeed(IFacultyServices s, int drive, int urge, EngineState g)
        {
            SpeechCatalogue cat = g.Speech;
            float ill = Ill;
            for (int c = 82; c <= 89; c++)
            {
                double v = s.GetChemical(c);
                if (v > ill) ill = (float)v;
            }
            string q = "", d;
            if (ill > Ill)
            {
                q = GetQualifier((float)(((double)ill - Ill) * IllScale));
                d = SpokenWithSpace(Specials, 11);                       // "ill"
            }
            else
            {
                int k = drive;
                float level = -999f;
                if (drive == -1)
                {
                    for (int i = 0; i < 20; i++)
                    {
                        double v = s.GetDriveLevel(i);
                        if (v > level) { level = (float)v; k = i; }
                    }
                }
                else level = (float)s.GetDriveLevel(drive);
                if (level < Need)
                {
                    if (drive == -1) d = SpokenWithSpace(Specials, 4);  // "happy"
                    else
                    {
                        q = GetQualifier((float)(((double)Need - level) * NiceScale));
                        d = SpokenWithSpace(NiceDrives, k);
                    }
                }
                else
                {
                    q = GetQualifier((float)(((double)level - Need) * NeedScale));
                    d = SpokenWithSpace(DriveWords, k);
                }
            }
            var outp = new StringBuilder();
            foreach (char ch in cat.TranslateToLocal("pqd"))
            {
                if (ch == 'd') outp.Append(d);
                else if (ch == 'p') SayPersonal(outp, replace: false, cat);
                else if (ch == 'q') outp.Append(q);
            }
            StackSentence(DropLast(outp), true, urge, -1, -1);
        }

        /// <summary>LinguisticFaculty::ExpressOpinion @00439B10 ("poc": "[me] like rain"):
        /// what the creature thinks of a creature or the hand, from the friend-or-foe lobe.
        /// Liked but not trusted, or disliked but not feared: a need instead.</summary>
        public void ExpressOpinion(IFacultyServices s, CreatureState me, long about, int urge, EngineState g)
        {
            if (about == 0 || s.IsGarbage(about)) return;               // AgentHandle::IsInvalid
            SpeechCatalogue cat = g.Speech;
            s.GetOpinionOfCreature(about, out float like, out float other);
            bool otherGrendel = s.IsCreature(about) && s.GetGenus(about) == 2;
            string opinion;
            if (like > Opinion && (s.GetGenus(me.Self) != 2 || (s.GetGenus(me.Self) == 2 && otherGrendel)))
            {
                if (other < Opinion)
                {
                    float angry = (float)s.GetDriveLevel(12);
                    ExpressNeed(s, s.GetDriveLevel(10) < angry ? 12 : 10, urge, g);
                    return;
                }
                opinion = like > StrongOpinion && s.GetGenus(me.Self) != 2
                    ? SpokenWithSpace(Specials, 7)                        // "love"
                    : SpokenWithSpace(Specials, 5);                       // "like"
            }
            else
            {
                if (!(like < -Opinion)) return;
                if (other > -Opinion)
                {
                    float friendly = (float)s.GetDriveLevel(13);
                    ExpressNeed(s, s.GetDriveLevel(8) < friendly ? 13 : 8, urge, g);
                    return;
                }
                opinion = like < -StrongOpinion
                    ? SpokenWithSpace(Specials, 8)                        // "hate"
                    : SpokenWithSpace(Specials, 6);                       // "dislike"
            }
            var outp = new StringBuilder();
            foreach (char ch in cat.TranslateToLocal("poc"))
            {
                if (ch == 'c')
                {
                    if (s.IsCreature(about))
                    {
                        // its name, if it has learnt one; otherwise what kind of thing it is
                        string platonic = s.GetCreaturePlatonicWord(about, Personal, 0);
                        string name = s.GetCreatureWord(about, Personal, 0);
                        if (name.Length == 0 || platonic == cat.LearntPersonal
                            || platonic == Words[Personal][0].Platonic)
                            name = Words[Nouns][s.GetCategoryIdOfAgent(about)].Spoken;
                        outp.Append(name).Append(' ');
                    }
                    else if (s.IsPointerAgent(about))
                        outp.Append(SpokenWithSpace(Nouns, s.GetCategoryIdOfAgent(s.GetPointer())));
                }
                else if (ch == 'o') outp.Append(opinion);
                else if (ch == 'p') SayPersonal(outp, replace: false, cat);
            }
            StackSentence(DropLast(outp), true, urge, -1, -1);
        }
    }
}
