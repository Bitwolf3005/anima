using System.Collections.Generic;
using System.Text;

namespace Anima.C2E.Life.Faculties{
    /// <summary>What LinguisticFaculty::ParseSentence makes of a sentence: a pattern of word
    /// types ("pvn", "g", "2o" ...) and, per word list, the word heard.</summary>
    public sealed class ParsedSentence
    {
        public string Pattern = "";
        /// <summary>The int[8] the engine fills, -1 = none: 0 verb, 1 noun, 2 drive (a need
        /// or its "nice" word), 3 special, 4 qualifier, 5 personal, 6 drive (the same as 2),
        /// 7 creature (an index into <see cref="IFacultyServices.GetCreatureCollection"/>).</summary>
        public readonly int[] Slots = { -1, -1, -1, -1, -1, -1, -1, -1 };
        public int Verb => Slots[0];
        public int Noun => Slots[1];
        public int Special => Slots[3];
        public int Creature => Slots[7];
    }
}
