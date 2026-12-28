using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Faculties{
    /// <summary>
    /// A stimulus (struct Stimulus, 0x60 bytes, Stimulus::Stimulus @00433E50): what happened
    /// to the creature, as the world tells it. The sensory faculty holds one per stimulus gene
    /// (<see cref="SensoryFaculty.Stimuli"/>); CAOS URGE, SWAY and ORDR build one directly.
    /// See <see cref="Creature.Stimulate(Stimulus)"/>.
    /// </summary>
    public sealed class Stimulus
    {
        /// <summary>+00: the stimulus gene to use (STIM), or -1: this stimulus itself.</summary>
        public int Gene = -1;
        /// <summary>+04: who receives it (Stimulus::Process): 0 those who hear the sender, 1
        /// those who see it, 2 those touching it, 3 <see cref="To"/> only.</summary>
        public int Type = -1;
        /// <summary>+08: the event number of the script that sent it (synchronous learning
        /// compares it with the script the current decision expects).</summary>
        public int Event = -1;
        /// <summary>+0C: the sender (0 = none: the creature reacts but does not learn).</summary>
        public long From;
        /// <summary>+10: the receiver (type 3), or the creature itself in a gene's slot.</summary>
        public long To;
        /// <summary>+14: noun input strength (a gene's significance). Above 1 it forces the
        /// creature's attention to <see cref="Noun"/> instead.</summary>
        public float NounStrength;
        /// <summary>+18: verb input strength (0 from a gene). Above 1 it forces the decision
        /// <see cref="Verb"/>.</summary>
        public float VerbStrength;
        /// <summary>+1C: the noun (attention) neuron; -1 in a gene's slot, the sender's category
        /// for a broadcast URGE.</summary>
        public int Noun = -1;
        /// <summary>+20: the verb, a script offset (a gene's "input"; 255 there = -1).</summary>
        public int Verb = -1;
        /// <summary>+24: a sentence the creature hears (ORDR).</summary>
        public string Sentence = "";
        /// <summary>+34 (a byte): 0x04 = still felt while asleep (at half noun and verb
        /// strength); 0x10, 0x20, 0x40, 0x80 = chemical 0-3 changes without reinforcing.</summary>
        public int Features;
        /// <summary>+38, +48: biochemistry chemical numbers (0 = none) and amounts.</summary>
        public readonly (int Chemical, float Amount)[] Chemicals = new (int, float)[4];
        /// <summary>+58: the amounts are multiplied by this (STIM's strength).</summary>
        public float Multiplier = 1f;
        /// <summary>+5C: no reinforcement at all (STIM with strength 0).</summary>
        public bool NoLearning;

        public Stimulus Clone()
        {
            var c = new Stimulus { Gene = Gene, Type = Type, Event = Event, From = From, To = To,
                NounStrength = NounStrength, VerbStrength = VerbStrength, Noun = Noun, Verb = Verb,
                Sentence = Sentence, Features = Features, Multiplier = Multiplier, NoLearning = NoLearning };
            Chemicals.CopyTo(c.Chemicals, 0);
            return c;
        }

        /// <summary>CAOS STIM: stimulus gene <paramref name="gene"/>; strength 0 means 1, without
        /// learning (Command_STIM @0045C7C0).</summary>
        public static Stimulus FromGene(int gene, float strength, long from = 0, int scriptEvent = -1) =>
            new Stimulus { Gene = gene, From = from, Event = scriptEvent,
                           Multiplier = strength == 0f ? 1f : strength, NoLearning = strength == 0f };

        /// <summary>CAOS URGE: a noun and a verb (Command_URGE @0045C950).</summary>
        public static Stimulus Urge(int noun, float nounStrength, int verb, float verbStrength, long from = 0) =>
            new Stimulus { Noun = noun, NounStrength = nounStrength, Verb = verb, VerbStrength = verbStrength, From = from };

        /// <summary>CAOS SWAY: up to four chemical changes, given as stimulus chemical numbers
        /// (255 = none; Command_SWAY @0045CAC0, Stimulus::StimChemToBioChem).</summary>
        public static Stimulus Sway((int StimChemical, float Amount)[] changes, long from = 0)
        {
            var s = new Stimulus { From = from };
            for (int k = 0; k < 4 && k < changes.Length; k++)
                s.Chemicals[k] = (Genetics.Expression.StimChem(changes[k].StimChemical), changes[k].Amount);
            return s;
        }

        /// <summary>CAOS ORDR: a spoken sentence (Command_ORDR @0045CC50).</summary>
        public static Stimulus Order(string sentence, long from = 0) =>
            new Stimulus { Sentence = sentence, From = from };
    }
}
