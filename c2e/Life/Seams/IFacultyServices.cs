using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Life{
    /// <summary>
    /// Everything a faculty reaches outside itself, one method per engine call, named after
    /// the engine's methods. Agents are opaque handles chosen by the host (0 = no agent).
    /// The faculties call these in exactly the order the engine does, so a log of the
    /// engine's calls can stand in for the creature and the world (that is how the checks
    /// work). <see cref="Creature"/> implements it from its own faculties and an
    /// <see cref="ICreatureHost"/>.
    /// Methods returning <c>double</c> are the ones whose engine result comes back on the
    /// x87 stack: the faculties use the value unrounded.
    /// </summary>
    public interface IFacultyServices
    {
        // --- the brain and chemicals (other faculties) -----------------------------------
        void SetInput(string lobe, int neuron, float value);
        int GetWinningId(string lobe);
        double GetNeuronState(string lobe, int neuron, int state);
        bool BrainActive { get; }
        /// <summary>Biochemistry::SetChemical (the room's smells).</summary>
        void SetChemical(int chemical, float value);
        double GetDriveLevel(int drive);

        // --- the creature ------------------------------------------------------------------
        /// <summary>Gene expression for the life stage just reached.</summary>
        void ReadFromGenome();
        /// <summary>Whether the body parts of the next life stage are ready.</summary>
        bool PrepareForAgeing(int nextStage);
        void SendAgeEvent();
        void SetWhetherDead(bool dead);
        bool IsPregnant();
        /// <summary>Creature::TrackIt: follow the "it" agent's position.</summary>
        void TrackIt();
        string GetShortMoniker(long creature);
        string GetMotherMoniker(long creature);
        string GetFatherMoniker(long creature);
        int GetCreatureSex(long creature);
        double GetSensoryDistanceFromAgent(long agent);
        Vec2 GetNosePosition();

        // --- scripts (this creature's virtual machine) -----------------------------------
        /// <summary>Run the script (family, genus, species, event) on this creature; 0 when
        /// it started.</summary>
        int ExecuteScriptForClassifier(int family, int genus, int species, int eventNo);
        void StopAllScripts();
        /// <summary>ResetAnimationString @0042F650 (+0x74C emptied, cursor +0x7A8 back): the animation string is
        /// part of the host's skeleton too. Default: only the state's copy.</summary>
        void ResetAnimationString(CreatureState c) => c.Animation = "";
        bool VmIsRunning();

        // --- speech ----------------------------------------------------------------------
        long GetNearestCreatureOrPointer();
        /// <summary>LinguisticFaculty's remark builders (the creature answers these itself;
        /// they are calls so that a faculty update can be checked on its own).</summary>
        void SayWhatDoing(int urge);
        void ExpressNeed(int drive, int urge);
        void ExpressOpinion(long about, int urge);
        void Say(string text);
        void Shout(string text, int a, int b);
        /// <summary>Biochemistry::GetChemical.</summary>
        double GetChemical(int chemical);
        /// <summary>SensoryFaculty::GetOpinionOfCreature @00446650: the friend-or-foe neuron's
        /// states 0 (like) and 2 for the agent, 0 if it has no slot.</summary>
        void GetOpinionOfCreature(long agent, out float like, out float other);
        bool IsPointerAgent(long agent);
        /// <summary>Another creature's word (its LinguisticFaculty::GetPlatonicWord and
        /// GetWord).</summary>
        string GetCreaturePlatonicWord(long creature, int list, int index);
        string GetCreatureWord(long creature, int list, int index);
        float GetCreatureWordStrength(long creature, int list, int index);
        /// <summary>AgentManager::GetCreatureCollection: every creature, in the engine's order.</summary>
        long[] GetCreatureCollection();

        // --- agents and the world --------------------------------------------------------
        /// <summary>An agent that has been killed: handles to it read as no agent.</summary>
        bool IsGarbage(long agent);
        bool IsCreature(long agent);
        long GetCarrier(long agent);
        long GetCarried(long agent);
        int GetMovementStatus(long agent);
        bool IsStopped(long agent);
        Vec2 GetPosition(long agent);
        Vec2 GetCentre(long agent);
        double GetWidth(long agent);
        double GetHeight(long agent);
        double GetCAIncrease(long agent);
        double GetVisualRange(long agent);
        int GetFamily(long agent);
        int GetGenus(long agent);
        int TestAttributes(long agent, int mask);
        Vec2 WhereShouldCreaturesPressMe(long agent);
        bool GetRoomID(long agent, out int room);
        bool CanSee(long viewer, long agent);
        void SetWhetherHighlighted(long agent, bool on, int r, int g, int b);
        long GetSelectedCreature();
        double DistanceToNearestCreature(int sex, int genus);
        double Mood();
        double Threat();
        bool GetRoomIDForPoint(Vec2 point, out int room);
        float GetRoomProperty(int room, int ca);
        float GetRoomPropertyMinusMyContribution(long agent);
        int GetCategoryIdOfAgent(long agent);
        int GetCategoryIdFromSmellId(int smell);
        /// <summary>The agents this creature can see (AgentManager::FindBySightAndFGS).</summary>
        long[] FindBySight(long viewer);
        void ClearSeenFriendsOrFoes();
        void SetSeenFriendOrFoe(long agent);
        /// <summary>Brain::SetNeuronState @004022C0 by lobe token (ignored out of range).</summary>
        void SetNeuronState(string lobe, int neuron, int state, float value);
        /// <summary>Another creature's life state (its LifeFaculty+3C).</summary>
        LifeState GetCreatureLifeState(long creature);
        /// <summary>A creature's moniker (GenomeStore::MonikerAsString of genome slot 0).</summary>
        string GetMoniker(long creature);
        /// <summary>World::GetUniqueIdentifier: what a creature remembers the hand by.</summary>
        string GetWorldUniqueIdentifier();
        /// <summary>PointerAgent::GetName: the hand's name (CAOS HAND).</summary>
        string GetPointerName();
        /// <summary>Another creature's SensoryFaculty::AssignFriendOrFoeByMoniker @00446E10
        /// (ResolveFriendAndFoe tells the others this creature is back).</summary>
        bool AssignFriendOrFoeByMoniker(long creature, string moniker, long agent);
        /// <summary>Debug option (App+9A): highlight what creatures attend to.</summary>
        bool HighlightAttention { get; }

        // --- stimuli (SensoryFaculty::Stimulate) -----------------------------------------
        /// <summary>Biochemistry::AddChemical.</summary>
        void AddChemical(int chemical, float amount);
        /// <summary>LinguisticFaculty::GetPlatonicWord: word <paramref name="index"/> of word
        /// list <paramref name="list"/> as the catalogue gave it (list 5, word 0: the
        /// creature's own name).</summary>
        string GetPlatonicWord(int list, int index);
        /// <summary>LifeFaculty::SetWhetherAsleep.</summary>
        void SetWhetherAsleep(bool asleep);
        /// <summary>LinguisticFaculty::HearSentence: the creature hears a sentence (word
        /// learning, heard commands; <see cref="LinguisticFaculty.HearSentence"/>).</summary>
        void HearSentence(long from, string sentence, int verb, int noun);

        // --- what HearSentence reaches ---------------------------------------------------
        /// <summary>SensoryFaculty::Stimulate(from, gene, -1, 1.0, false) @00444240.</summary>
        void StimulateFrom(long from, int gene);
        /// <summary>SensoryFaculty::PayAttentionToCreature @00445760: the category, or -1.</summary>
        int PayAttentionToCreature(long creature);
        /// <summary>SensoryFaculty::PayAttentionToAgent @00446880: the category, or -1.</summary>
        int PayAttentionToAgent(long agent);
        /// <summary>SensoryFaculty::GetKnownAgent @0043CD60: the agent it knows of a category.</summary>
        long GetKnownAgent(int category);
        /// <summary>Brain::GetKnowledge @00402480: what it learnt dreaming about a drive.</summary>
        Anima.C2E.Life.Brain.Knowledge GetKnowledge(int drive);
        /// <summary>Agent::IsTouching @0048E8C0 on the hand (0, 0): the agent under it, 0 = none.</summary>
        long PointerIsTouching();
        /// <summary>SensoryFaculty::GetCategoryName @00445460 ("" out of range).</summary>
        string GetCategoryName(int category);
        /// <summary>World::GetGameVar, read as an integer.</summary>
        int GetGameVarInteger(string name);
        /// <summary>The hand (thePointer).</summary>
        long GetPointer();
    }
}
