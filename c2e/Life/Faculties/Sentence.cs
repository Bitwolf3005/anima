using System.Collections.Generic;
using System.Text;

namespace Anima.C2E.Life.Faculties{
    /// <summary>A sentence waiting to be spoken (SentenceToSpeak).</summary>
    public sealed class Sentence
    {
        public string Text = "";
        /// <summary>+10, +14: passed on to Shout (the verb and noun the remark is about, or -1).</summary>
        public int A, B;
        public bool Shout;
        /// <summary>Updates to wait after this one before the next is spoken.</summary>
        public int Delay;
    }
}
