using System;
using System.Collections.Generic;

namespace Anima.C2E.Life.Faculties{
    /// <summary>SensoryFaculty: the creature's situation, "it", drives and smells into the
    /// brain, a representative agent for each of the 40 categories, then vision
    /// (SensoryFaculty.obj).</summary>
    public sealed class SensoryFaculty : IFaculty
    {
        bool IFaculty.Active { get => Active; set => Active = value; }
        void IFaculty.Update(Creature c) => Update(c.Services, c.State, c.Life, c.Engine);

        public const int NumCategories = 40;                       // ourNumCategories @005E3560
        public const int NumStimuli = 99;
        public const int MySmells = 165;                           // chemicals 165-184: the room's CAs

        static readonly float OneSeventh = 1f / 7f;                // @005ACE58
        const double NearX = 128.0, FullX = 255.0;                 // @005ACE54, @005ACE50
        static readonly float Inv255 = 1f / 255f;                  // @005AC18C
        static readonly float SizeScale = 0.002f;                  // @005ACE4C
        static readonly float NounKeep = 0.2f;                     // @005ACD30
        static readonly double NearEnough = 512.0 * 0.005f;        // @005ACE08 * @005ACE48
        const double Vision = 512.0;                               // @005ACE08

        public bool Active = true;
        /// <summary>+20: the agent the creature knows for each category ("what it sees").</summary>
        public readonly long[] Known = new long[NumCategories];
        public readonly Stimulus?[] Stimuli = new Stimulus?[NumStimuli];

        /// <summary>Not engine: tells a probe (terrarium beliefs) of each stimulus gene, sender and event; -1 for a
        /// stimulus applied as it is, -100 - d for DRIV d. Changes nothing.</summary>
        public Action<int, long, int>? Observer;
        /// <summary>+2550: the agents in the friend-or-foe lobe (forf), one slot per neuron
        /// but the last: the hand and the creatures this one has met.</summary>
        public readonly List<long> Friends = new List<long>();
        /// <summary>+2560: the moniker of each (the world's unique id for the hand), so that a
        /// friend is known again when it comes back (ResolveFriendAndFoe).</summary>
        public readonly List<string> FriendMonikers = new List<string>();
        /// <summary>+2570: the creature's age (LifeFaculty+50) when it last met each.</summary>
        public readonly List<int> FriendLastSeen = new List<int>();
        /// <summary>+257C: a new friend or foe got a slot this update (one per update;
        /// Update clears it).</summary>
        public byte AddedFriendOrFoe;
        /// <summary>+2584: each category's algorithm for choosing its representative (0-4,
        /// from the catalogue).</summary>
        public int[] Algorithms = new int[NumCategories];
        /// <summary>+14/+18: the chemical of each drive ("drive_chemical_numbers" in
        /// ChemicalNames.catalogue). A stimulus that changes one reinforces that drive.</summary>
        public int[] DriveChemicals =
            { 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161, 162, 199, 200, 201, 202, 203 };

        /// <summary>Decision (a script offset) to the agent script it expects, for synchronous
        /// learning (myAgentScriptMappings @0060D640, "Decision Offsets to Expected Agent
        /// Script" in Docking Station.catalogue).</summary>
        public static int[] ExpectedAgentScript = { -1, 1, 2, 0, -1, -1, 4, 5, -1, -1, -1, -1, 12, 3 };
        /// <summary>@005ACDF8: the feature bit that keeps chemical k from reinforcing.</summary>
        static readonly int[] NoTraining = { 0x10, 0x20, 0x40, 0x80 };
        const int WhileAsleep = 0x04;
        /// <summary>The "engine_synchronous_learning" game variable.</summary>
        public const string SynchronousLearning = "engine_synchronous_learning";

        /// <summary>SensoryFaculty::Stimulate(AgentHandle&amp;, int, int, float, bool) @00444240:
        /// stimulus gene <paramref name="gene"/>. Its slot remembers the sender, the receiver,
        /// the event, the multiplier and the no-learning flag; a copy is applied.</summary>
        public void Stimulate(IFacultyServices s, CreatureState c, LifeFaculty life, MotorFaculty motor,
                              long from, int gene, int scriptEvent, float multiplier, bool noLearning)
        {
            if (gene < 0 || gene >= NumStimuli) return;      // the engine does not check
            Observer?.Invoke(gene, from, scriptEvent);
            Stimulus st = Stimuli[gene] ??= new Stimulus();
            st.From = from;
            st.To = c.Self;
            st.Event = scriptEvent;
            st.Multiplier = multiplier;
            st.NoLearning = noLearning;
            Stimulate(s, c, life, motor, st.Clone());
        }

        /// <summary>SensoryFaculty::Stimulate(Stimulus) @004444D0. <paramref name="st"/> is the
        /// engine's by-value copy and is used up: a sleeper halves its strengths, and its
        /// sentence is cleared at the end.</summary>
        public void Stimulate(IFacultyServices s, CreatureState c, LifeFaculty life, MotorFaculty motor,
                              Stimulus st)
        {
            LifeState state = life.State;
            if (state == LifeState.Dead) { st.Sentence = ""; return; }
            if (state != LifeState.Alive && state != LifeState.Zombie)
            {
                if ((st.Features & WhileAsleep) == 0)
                {
                    // only its own name wakes a sleeper
                    if ((state == LifeState.Asleep || state == LifeState.Dreaming)
                        && st.Sentence == s.GetPlatonicWord(5, 0))
                        s.SetWhetherAsleep(false);
                    st.Sentence = "";
                    return;
                }
                st.VerbStrength = (float)(st.VerbStrength * 0.5);
                st.NounStrength = (float)(st.NounStrength * 0.5);
            }
            long from = MotorFaculty.Live(s, st.From);              // the by-value handle copy
            s.HearSentence(from, st.Sentence, st.Verb, st.Noun);
            double ns = st.NounStrength;
            if (ns > 1.0) motor.ForcedAttention = st.Noun;
            else if (ns != 0.0 && !double.IsNaN(ns)) s.SetInput("noun", st.Noun, st.NounStrength);
            double vs = st.VerbStrength;
            if (vs > 1.0) motor.ForcedDecision = st.Verb;
            else if (vs != 0.0 && !double.IsNaN(vs))
                s.SetInput("verb", Genetics.Expression.NeuronOfScriptOffset(st.Verb), st.VerbStrength);
            for (int k = 0; k < 4; k++)
            {
                var (ch, amount) = st.Chemicals[k];
                if (ch == 0) continue;
                double v = (double)amount * st.Multiplier;
                float a = v > 1.0 ? 1f : v >= -1.0 ? (float)v : -1f;      // NaN gives -1
                // SensoryFaculty::AdjustChemicalLevel @00444880 = Biochemistry::AddChemical
                if ((st.Features & NoTraining[k]) != 0 || st.NoLearning) s.AddChemical(ch, a);
                else AdjustChemicalLevelWithTraining(s, c, life, motor, ch, a, st.Event, from);
            }
            st.Sentence = "";
        }

        /// <summary>CAOS DRIV drive amount (CreatureHandlers::Command_DRIV @0045C0A0): the drive's chemical
        /// (+18 table) changes through <see cref="AdjustChemicalLevelWithTraining"/>, from OWNR, with the running
        /// script's event. The engine's bounds test is <c>-1 &lt; d || d &lt; count</c> (so a negative drive reads
        /// before the table); here a drive outside 0..count-1 does nothing. A chemical outside 0..255 does nothing.</summary>
        public void Drive(IFacultyServices s, CreatureState c, LifeFaculty life, MotorFaculty motor,
                          int drive, float amount, int scriptEvent, long from)
        {
            if (drive < 0 || drive >= DriveChemicals.Length) return;
            Observer?.Invoke(-100 - drive, from, scriptEvent);
            int ch = DriveChemicals[drive];
            if (ch < 0 || ch >= 256) return;
            AdjustChemicalLevelWithTraining(s, c, life, motor, ch, amount, scriptEvent, MotorFaculty.Live(s, from));
        }

        /// <summary>SensoryFaculty::AdjustChemicalLevelWithTraining @004448A0: a change to a
        /// drive's chemical from a sender reinforces the drive's "resp" neuron (an awake
        /// creature) or its "prox" neuron (otherwise). With synchronous learning on, a
        /// sender other than the creature itself and the hand only counts when the creature
        /// attends to it and the current decision expects the script that sent it.</summary>
        void AdjustChemicalLevelWithTraining(IFacultyServices s, CreatureState c, LifeFaculty life,
                                             MotorFaculty motor,
                                             int ch, float amount, int scriptEvent, long from)
        {
            s.AddChemical(ch, amount);
            int d = Array.IndexOf(DriveChemicals, ch);
            if (d < 0 || from == 0) return;
            if (life.State != LifeState.Alive)
            {
                s.SetInput("prox", d, amount);
                return;
            }
            bool ok = true;
            if (s.GetGameVarInteger(SynchronousLearning) == 1 && from != c.Self && from != s.GetPointer())
            {
                int dec = motor.Decision;
                // GetExpectedAgentScriptFromDecisionOffset @00406730: 0..13, else -1
                int expected = dec >= 0 && dec < ExpectedAgentScript.Length ? ExpectedAgentScript[dec] : -1;
                if (expected == -1 || scriptEvent == -1 || scriptEvent != expected) ok = false;
                if (MotorFaculty.Live(s, c.It) != from) ok = false;
                if (!ok) return;
            }
            s.SetInput("resp", d, amount);
        }

        /// <summary>SensoryFaculty::Update @00442CF0.</summary>
        public void Update(IFacultyServices s, CreatureState c, LifeFaculty life, EngineState g)
        {
            for (int k = 0; k < Friends.Count; k++)                 // CleanUpInvalidFriendAgentHandles
                if (Friends[k] != 0 && s.IsGarbage(Friends[k])) Friends[k] = 0;
            if (life.State != LifeState.Alive) return;
            long me = c.Self;
            void Inp(string lobe, int k, double v) => s.SetInput(lobe, k, (float)v);

            if (s.BrainActive)
            {
                Inp("situ", 1, s.GetCarrier(me) != 0 ? 1.0 : 0.0);
                Inp("situ", 0, life.Stage * (double)OneSeventh);
                Inp("situ", 2, s.GetCarried(me) != 0 ? 1.0 : 0.0);
                Inp("situ", 3, s.GetMovementStatus(me) == 4 ? 1.0 : 0.0);
                Inp("situ", 4, s.IsStopped(me) ? 0.0 : 1.0);
                double d = (float)s.DistanceToNearestCreature(life.Sex != 1 ? 1 : 2, c.Genus);
                double vr = s.GetVisualRange(me);
                if (d < vr) Inp("situ", 5, (vr - d) / vr);          // crowded
                Inp("situ", 6, s.Mood());
                Inp("situ", 7, s.Threat());
                long sel = s.GetSelectedCreature();
                Inp("situ", 8, me == sel ? 1.0 : 0.0);
            }

            long it = MotorFaculty.Live(s, c.It);
            if (it != 0)
            {
                double mx = s.GetPosition(me).X;
                double dx = Math.Abs(mx - s.GetPosition(it).X);
                if (dx < NearX) Inp("detl", 2, ((FullX - dx) - dx) * Inv255);
                if (s.GetMovementStatus(it) == 4) Inp("detl", it == s.GetCarried(me) ? 0 : 1, 1.0);
                double h = (float)s.GetHeight(it);
                Inp("detl", 8, (s.GetWidth(it) + h) * SizeScale);
                Inp("detl", 9, s.GetCAIncrease(it));
                Inp("detl", 10, s.IsStopped(it) ? 0.0 : 1.0);
                if (s.IsCreature(it)) ItIsACreature(s, me, it, life, Inp);
            }

            for (int k = 0; k < 20; k++) Inp("driv", k, s.GetDriveLevel(k));

            Vec2 nose = s.GetNosePosition();
            if (s.GetRoomIDForPoint(nose, out int room))
            {
                for (int k = 0; k < 20; k++)
                {
                    float v = s.GetRoomProperty(room, k);
                    s.SetChemical(MySmells + k, v);
                    int cat = s.GetCategoryIdFromSmellId(k);
                    if (cat == s.GetCategoryIdOfAgent(me)) v = s.GetRoomPropertyMinusMyContribution(me);
                    Inp("smel", cat, v);
                }
            }

            s.ClearSeenFriendsOrFoes();
            long[] visible = s.FindBySight(me);
            for (int k = 0; k < NumCategories; k++) ChooseRepresentative(s, me, k, visible, g);

            if (s.GetCarried(me) != 0)
            {
                int cat = s.GetCategoryIdOfAgent(s.GetCarried(me));
                if (cat >= 0 && cat < NumCategories)
                {
                    long carried = s.GetCarried(me);
                    if (s.TestAttributes(carried, 0x10) == 0)
                        Known[cat] = s.GetCarried(me);              // it sees what it carries
                }
            }

            for (int k = 0; k < NumCategories; k++)
            {
                if (!ValidSoft(s, k))
                {
                    Inp("visn", k, 0.0);
                    Inp("elvn", k, 0.0);
                    continue;
                }
                SetVisualInput(s, me, k);
            }
            AddedFriendOrFoe = 0;
        }

        /// <summary>SensoryFaculty::SetVisualInput @00444010: where the known agent of a
        /// category is, left/right and up/down, -1..1 (no validity check).</summary>
        void SetVisualInput(IFacultyServices s, long me, int k)
        {
            long a = Known[k];
            if (s.HighlightAttention) s.SetWhetherHighlighted(a, true, 0xFF, 0xFF, 0xFF);
            double x = (double)s.GetCentre(a).X - s.GetCentre(me).X;
            double y = (double)s.GetCentre(a).Y - s.GetCentre(me).Y;
            s.SetInput("visn", k, (float)Clamp1(x / Vision));
            s.SetInput("elvn", k, (float)Clamp1(y / Vision));
        }

        /// <summary>SensoryFaculty::PayAttentionToCreature @00445760: a creature it can see,
        /// while awake, becomes the one it knows of its category (its noun neuron's state 0
        /// cleared). The category, -1 if not a creature, not seen or not awake.</summary>
        public int PayAttentionToCreature(IFacultyServices s, long me, LifeFaculty life, long agent)
        {
            if (agent == 0 || s.IsGarbage(agent) || !s.IsCreature(agent)) return -1;
            if (!s.CanSee(me, agent) || life.State != LifeState.Alive) return -1;
            int cat = s.GetCategoryIdOfAgent(agent);
            if (Known[cat] != agent)
            {
                Known[cat] = agent;
                SetVisualInput(s, me, cat);
                s.SetNeuronState("noun", cat, 0, 0f);
            }
            return cat;
        }

        /// <summary>SensoryFaculty::PayAttentionToAgent @00446880: as for a creature, but any
        /// agent, and it is marked seen (SetSeenFriendOrFoe) instead of clearing the noun.
        /// Engine quirk: the range check lets category 40 through (index ourNumCategories).</summary>
        public int PayAttentionToAgent(IFacultyServices s, CreatureState me, LifeFaculty life, EngineState g, long agent)
        {
            if (agent == 0 || s.IsGarbage(agent)) return -1;
            if (!s.CanSee(me.Self, agent) || life.State != LifeState.Alive) return -1;
            int cat = s.GetCategoryIdOfAgent(agent);
            if (cat >= 0 && cat <= NumCategories)
            {
                if (cat == NumCategories && g.Quirks.Fixed(Quirk.Category40)) return -1;  // fixed: not a category
                if (cat == NumCategories)
                    throw new System.InvalidOperationException("PayAttentionToAgent: category 40 (the engine writes past Known[])");
                if (Known[cat] != agent)
                {
                    Known[cat] = agent;
                    SetSeenFriendOrFoe(s, me, life, g, agent);
                    SetVisualInput(s, me.Self, cat);
                }
            }
            return cat;
        }

        static double Clamp1(double v) => v > 1.0 ? 1.0 : v < -1.0 ? -1.0 : (float)v;

        /// <summary>detl 3-7 when "it" is a creature: parent, child, sibling, opposite sex of
        /// my kind.</summary>
        static void ItIsACreature(IFacultyServices s, long me, long it, LifeFaculty life,
                                  Action<string, int, double> inp)
        {
            inp("detl", 3, 1.0);
            bool parent = s.GetMotherMoniker(me) == s.GetShortMoniker(it)
                          || s.GetFatherMoniker(me) == s.GetShortMoniker(it);
            inp("detl", 5, parent ? 1.0 : 0.0);
            bool child = s.GetShortMoniker(me) == s.GetMotherMoniker(it)
                         || s.GetShortMoniker(me) == s.GetFatherMoniker(it);
            inp("detl", 6, child ? 1.0 : 0.0);
            bool sibling = s.GetMotherMoniker(me) == s.GetMotherMoniker(it)
                           || s.GetFatherMoniker(me) == s.GetFatherMoniker(it);
            inp("detl", 4, sibling ? 1.0 : 0.0);
            double v = 0.0;
            if (s.GetFamily(it) == s.GetFamily(me) && s.GetGenus(it) == s.GetGenus(me))
                v = s.GetCreatureSex(it) != life.Sex ? 1.0 : 0.0;
            inp("detl", 7, v);
        }

        /// <summary>AgentHandle::IsValid on a slot: a handle to a killed agent is cleared.</summary>
        bool Valid(IFacultyServices s, int k)
        {
            long a = Known[k];
            if (a == 0) return false;
            if (s.IsGarbage(a)) { Known[k] = 0; return false; }
            return true;
        }

        bool ValidSoft(IFacultyServices s, int k) => Valid(s, k);

        /// <summary>One category of the loop in Update: keep the agent the creature is
        /// attending to, or pick a new one from the visible agents of the category with its
        /// algorithm: 0 nearest, 1 random, 2 nearest in my room, 3 vertically nearest to my
        /// feet, 4 one of the 5 nearest at random.</summary>
        // scratch lists for ChooseRepresentative, reused to avoid allocating per category
        readonly List<long> _cands = new List<long>(), _nearH = new List<long>();
        readonly List<double> _nearD = new List<double>();

        void ChooseRepresentative(IFacultyServices s, long me, int k, long[] visible, EngineState g)
        {
            long cur = MotorFaculty.Live(s, Known[k]);
            if (Valid(s, k)) s.SetWhetherHighlighted(Known[k], false, 0xFF, 0, 0);
            if (Valid(s, k) && s.CanSee(me, Known[k]))
            {
                if (s.GetNeuronState("noun", k, 0) > NounKeep)
                {
                    s.SetSeenFriendOrFoe(Known[k]);                  // keeps attending
                    return;
                }
            }
            Known[k] = 0;
            var cands = _cands;
            cands.Clear();
            foreach (long h in visible)
                if (s.GetCategoryIdOfAgent(h) == k) cands.Add(h);
            int alg = Algorithms[k];
            if (alg < 0 || alg > 4) alg = 0;
            int pick = -1;
            if (alg == 1 && !s.VmIsRunning()) pick = (g.Next15() * cands.Count) >> 15;
            long rep = 0;
            var nearH = _nearH;
            var nearD = _nearD;
            nearH.Clear();
            nearD.Clear();
            for (int i = 0; i < cands.Count; i++)
            {
                long h = cands[i];
                if (alg == 1)
                {
                    if (i == pick || (s.VmIsRunning() && h == cur)) { rep = h; break; }
                }
                else if (alg == 4)
                {
                    if (s.VmIsRunning() && h == cur) { Known[k] = h; break; }
                }
                else if (alg == 2)
                {
                    if (!s.GetRoomID(me, out int mine)) continue;
                    if (!s.GetRoomID(h, out int theirs) || mine != theirs) continue;
                }
                if (rep == 0) rep = h;
                else if (alg == 0 || alg == 2 || alg == 4)
                {
                    double dist = (float)s.GetSensoryDistanceFromAgent(h);
                    if (alg == 4)
                    {
                        int j = 0;
                        while (j != nearD.Count && !(dist < nearD[j])) j++;
                        if (j < 5)
                        {
                            nearH.Insert(j, h);
                            nearD.Insert(j, dist);
                            if (j != nearD.Count - 1 && nearD.Count > 5)
                            {
                                nearH.RemoveAt(nearH.Count - 1);
                                nearD.RemoveAt(nearD.Count - 1);
                            }
                        }
                    }
                    else if (dist < s.GetSensoryDistanceFromAgent(rep)) rep = h;   // nearer
                }
                else if (alg == 3)
                {
                    double a = Feet(s, me);
                    double da = (float)Math.Abs(a - s.WhereShouldCreaturesPressMe(rep).Y);
                    double b = Feet(s, me);
                    if (Math.Abs(b - s.WhereShouldCreaturesPressMe(h).Y) < da) rep = h;
                }
            }
            if (alg == 4 && Known[k] == 0 && nearH.Count > 0)
            {
                // one of the nearest
                int j = (g.Next15() * nearH.Count) >> 15;
                while (j != 0)
                {
                    if (nearD[j] <= NearEnough) break;
                    nearH.RemoveAt(j);
                    nearD.RemoveAt(j);
                    j = (g.Next15() * nearH.Count) >> 15;
                }
                Known[k] = nearH[j];
            }
            if (!ValidSoft(s, k)) Known[k] = rep;
            s.SetSeenFriendOrFoe(Known[k]);
        }

        static double Feet(IFacultyServices s, long me)
        {
            double y = s.GetPosition(me).Y;
            return (float)(s.GetHeight(me) + y);
        }

        // ------------------------------------------------------------------------------------
        // friend-or-foe memory: a slot (and a forf neuron) per creature met, and the hand
        // ------------------------------------------------------------------------------------

        static readonly float Relative = 0.8f, Stranger = 0.225f;   // pushed as constants

        /// <summary>SensoryFaculty::ClearSeenFriendsOrFoes @00446A30: nobody seen yet.</summary>
        public void ClearSeenFriendsOrFoes(IFacultyServices s)
        {
            for (int i = 0; i < Friends.Count; i++)
            {
                s.SetNeuronState("forf", i, 5, 0f);
                s.SetNeuronState("forf", i, 7, 0f);
            }
        }

        /// <summary>SensoryFaculty::SetSeenFriendOrFoe @00446970: the creature sees a creature
        /// or the hand. One it knows is marked as seen (forf state 5); a new one gets a slot.</summary>
        public void SetSeenFriendOrFoe(IFacultyServices s, CreatureState me, LifeFaculty life, EngineState g, long agent)
        {
            if (s.IsGarbage(agent)) return;                                // AgentHandle::IsInvalid
            if (!s.IsCreature(agent) && !s.IsPointerAgent(agent)) return;
            for (int i = 0; i < Friends.Count; i++)
                if (Friends[i] == agent) { s.SetNeuronState("forf", i, 5, 1f); return; }
            int k = AddFriendOrFoe(s, me, life, g, agent);
            if (k != -1) s.SetNeuronState("forf", k, 5, 1f);
        }

        /// <summary>AgentHandle::IsInvalid on a slot (clears a handle to an agent gone).</summary>
        bool SlotInvalid(IFacultyServices s, int i)
        {
            long h = Friends[i];
            bool gone = s.IsGarbage(h);
            if (h != 0 && gone) Friends[i] = 0;
            return h == 0 || gone;
        }

        /// <summary>SensoryFaculty::AddFriendOrFoe @00445890: a creature or the hand not yet
        /// in the friend-or-foe lobe gets a slot: the first free one never used, or else the
        /// first free one. At most one per update. A creature starts liked a little (forf state
        /// 0 = 0.225, or 0.8 for a "relative"), the hand with state 4 = -1. The slot keeps the
        /// moniker, and the comb lobe is primed for the good and bad actions on the agent's
        /// category. Returns the slot, or -1.</summary>
        public int AddFriendOrFoe(IFacultyServices s, CreatureState me, LifeFaculty life, EngineState g, long agent)
        {
            if (AddedFriendOrFoe != 0) return -1;
            if (s.IsGarbage(agent)) return -1;
            if (s.IsCreature(agent) && s.GetCreatureLifeState(agent) == LifeState.Dead) return -1;
            if (!s.IsCreature(agent) && !s.IsPointerAgent(agent)) return -1;
            if (Friends.Contains(agent)) return -1;
            int slot = -1;
            for (int i = 0; i < Friends.Count; i++)
            {
                if (SlotInvalid(s, i) && FriendMonikers[i].Length == 0) { slot = i; break; }
                if (SlotInvalid(s, i) && (FriendLastSeen[i] < -1 || slot == -1)) slot = i;
            }
            if (slot == -1) return -1;
            Friends[slot] = agent;
            if (s.IsCreature(agent))
            {
                // (the engine asks whether this creature itself is dead here)
                if (life.State == LifeState.Dead) return -1;
                FriendMonikers[slot] = s.GetMoniker(agent);
                // The engine compares this creature's own monikers with each other where it
                // means to compare them with the other creature's (parent, child, sibling):
                // it calls a creature a relative if its own moniker is its mother's or its
                // father's, and the second test compares its mother's moniker with itself, so
                // every other creature gets the second value.
                long self = me.Self;
                if (g.Quirks.Fixed(Quirk.KinOwnParents))
                {
                    // fixed: parent or child = relative; same mother = state 0 = 0.225; anyone
                    // else a stranger (0.175 for a non-grendel, state 4 = -1 for a grendel)
                    string mine = s.GetShortMoniker(self), theirs = s.GetShortMoniker(agent);
                    string myMum = s.GetMotherMoniker(self), theirMum = s.GetMotherMoniker(agent);
                    bool kin = (mine.Length > 0 && (s.GetMotherMoniker(agent) == mine || s.GetFatherMoniker(agent) == mine))
                               || (theirs.Length > 0 && (myMum == theirs || s.GetFatherMoniker(self) == theirs));
                    if (kin) s.SetNeuronState("forf", slot, 0, Relative);
                    else if (myMum.Length > 0 && myMum == theirMum) s.SetNeuronState("forf", slot, 0, Stranger);
                    else if (s.GetGenus(agent) != 2) s.SetNeuronState("forf", slot, 0, 0.175f);
                    else s.SetNeuronState("forf", slot, 4, -1f);
                }
                else
                {
                bool relative = s.GetMotherMoniker(self) == s.GetShortMoniker(self)
                                || s.GetFatherMoniker(self) == s.GetShortMoniker(self)
                                || s.GetShortMoniker(self) == s.GetMotherMoniker(self)
                                || s.GetShortMoniker(self) == s.GetFatherMoniker(self);
                if (relative) s.SetNeuronState("forf", slot, 0, Relative);
                else if (s.GetMotherMoniker(self) == s.GetMotherMoniker(self))
                    s.SetNeuronState("forf", slot, 0, Stranger);
                // (otherwise, never: 0.175 for a non-grendel, or state 4 = -1)
                }
            }
            else
            {
                FriendMonikers[slot] = s.GetWorldUniqueIdentifier();
                s.SetNeuronState("forf", slot, 4, -1f);
            }
            FriendLastSeen[slot] = life.Age;
            s.SetNeuronState("forf", slot, 7, 1f);
            SpeechCatalogue cat = g.Speech;
            foreach (int script in cat.BadActionScripts)
                s.SetNeuronState("comb", NumCategories * Genetics.Expression.NeuronOfScriptOffset(script)
                                         + s.GetCategoryIdOfAgent(agent), 7, 1f);
            foreach (int script in cat.GoodActionScripts)
                s.SetNeuronState("comb", NumCategories * Genetics.Expression.NeuronOfScriptOffset(script)
                                         + s.GetCategoryIdOfAgent(agent), 7, 1f);
            AddedFriendOrFoe = 1;
            return slot;
        }

        /// <summary>SensoryFaculty::GetOpinionOfCreature @00446650: forf states 0 and 2 of
        /// the agent's slot (0 if it has none).</summary>
        public void GetOpinionOfCreature(IFacultyServices s, long agent, out float like, out float other)
        {
            like = other = 0f;
            if (agent == 0 || s.IsGarbage(agent)) return;                  // AgentHandle::IsValid
            for (int i = 0; i < Friends.Count; i++)
                if (Friends[i] == agent)
                {
                    like = (float)s.GetNeuronState("forf", i, 0);
                    other = (float)s.GetNeuronState("forf", i, 2);
                    return;                                                // the first slot holding it
                }
        }

        /// <summary>SensoryFaculty::ResolveFriendAndFoe @00446A90 (Creature::OwnRead, after a
        /// creature is read): slots find their agents again by moniker. A slot still holding a
        /// live agent only gets its last-seen age refreshed, and from the first such slot on
        /// (engine quirk: one flag) no more slots are looked up. A slot looked up whose moniker
        /// is the world's unique id gets the hand back, with its name relearnt as the noun of
        /// its category; any other is matched against every creature's moniker (the last match
        /// wins). If no slot held a live agent, every other creature is then told this one is
        /// back (AssignFriendOrFoeByMoniker on each).</summary>
        public void ResolveFriendAndFoe(IFacultyServices s, CreatureState me, LifeFaculty life,
                                        LinguisticFaculty ling, EngineState g)
        {
            long[] all = s.GetCreatureCollection();
            bool noneValid = true;
            for (int i = 0; i < Friends.Count; i++)
            {
                if (Friends[i] != 0 && !s.IsGarbage(Friends[i]))     // AgentHandle::IsValid
                {
                    FriendLastSeen[i] = life.Age;
                    noneValid = false;
                    continue;
                }
                if (FriendMonikers[i].Length == 0) continue;
                if (!noneValid && !g.Quirks.Fixed(Quirk.FriendOrFoeReload)) continue;   // fixed: every slot looked up
                if (FriendMonikers[i] == s.GetWorldUniqueIdentifier())
                {
                    long hand = s.GetPointer();
                    Friends[i] = hand;
                    FriendLastSeen[i] = life.Age;
                    int cat = s.GetCategoryIdOfAgent(hand);
                    ling.ClearWordStrength(LinguisticFaculty.Nouns, cat);
                    ling.SetWord(LinguisticFaculty.Nouns, cat, s.GetPointerName(), life.Stage, true, g.Speech);
                    continue;
                }
                foreach (long c in all)
                    if (FriendMonikers[i] == s.GetMoniker(c))
                    {
                        Friends[i] = c;
                        FriendLastSeen[i] = life.Age;
                    }
            }
            if (!noneValid) return;
            foreach (long c in all)
                if (c != me.Self) s.AssignFriendOrFoeByMoniker(c, me.Moniker, me.Self);
        }

        /// <summary>SensoryFaculty::AssignFriendOrFoeByMoniker @00446E10: the first slot with
        /// this moniker gets the agent and this creature's age. False if there is none.</summary>
        public bool AssignFriendOrFoeByMoniker(string moniker, long agent, LifeFaculty life)
        {
            for (int i = 0; i < Friends.Count; i++)
                if (FriendMonikers[i] == moniker)
                {
                    Friends[i] = agent;
                    FriendLastSeen[i] = life.Age;
                    return true;
                }
            return false;
        }

        /// <summary>SensoryFaculty::RemoveFriendAndFoe @00446FE0: forget an agent. When a
        /// creature dies the host calls this on every creature (RemoveFromAllFriendAndFoe).</summary>
        public void RemoveFriendAndFoe(long agent)
        {
            int i = Friends.IndexOf(agent);
            if (i < 0) return;
            FriendLastSeen[i] = 0;
            FriendMonikers[i] = "";
            Friends[i] = 0;
        }

    }
}
