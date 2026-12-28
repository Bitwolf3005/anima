using Anima.C2E.Life.Faculties;

namespace Anima.C2E.Life{
    /// <summary>
    /// What a world (2D, 3D, a server, a test) provides to a <see cref="Creature"/>: the
    /// creature's body and senses, other agents, rooms, scripts and events. Agents are opaque
    /// handles the host chooses (0 = none); the creature's own handle is
    /// <see cref="CreatureState.Self"/>.
    ///
    /// The creature calls these in the original engine's order, and uses the shared
    /// <see cref="EngineState"/> random generator in between, so a host that answers like the
    /// original engine gets the original behaviour tick for tick.
    /// </summary>
    public interface ICreatureHost
    {
        // --- life events ---------------------------------------------------------------------
        /// <summary>Whether the body parts of the next life stage are ready (the engine loads
        /// them in the background; false makes the creature wait and ask again).</summary>
        bool PrepareForAgeing(Creature c, int nextStage);
        /// <summary>The creature reached a new life stage (history event, new body).</summary>
        void Aged(Creature c);
        /// <summary>The creature died. The engine then: drops it if it is carried, removes it
        /// from every creature's friends and foes, runs its "dead" script (event 72) and adds
        /// a history event.</summary>
        void Died(Creature c);
        /// <summary>Run event script <paramref name="eventNo"/> on the creature (LifeFaculty
        /// fires 58 on becoming unconscious).</summary>
        void FireScript(Creature c, int eventNo);

        // --- the creature's scripts ----------------------------------------------------------
        /// <summary>Run the creature's script for (family, genus, species, event); 0 when it
        /// started (the action scripts are events 16 + action, 32 + action on creatures,
        /// and 64 + involuntary action).</summary>
        int ExecuteScriptForClassifier(Creature c, int family, int genus, int species, int eventNo);
        void StopAllScripts(Creature c);
        /// <summary>ResetAnimationString @0042F650 on the host's skeleton (the state's copy is already empty).</summary>
        void ResetAnimationString(Creature c) { }
        bool VmIsRunning(Creature c);

        // --- speech --------------------------------------------------------------------------
        /// <summary>The nearest creature or the hand within reach.</summary>
        long GetNearestCreatureOrPointer(Creature c);
        /// <summary>The creature says a sentence (LinguisticFaculty::Say: its voice, and script
        /// 126 on every agent with the text). Remarks it builds itself are queued on
        /// <see cref="LinguisticFaculty.Queue"/> and come here when their time comes.</summary>
        void Say(Creature c, string text);
        /// <summary>LinguisticFaculty::Shout: the sentence as a stimulus to those who hear it
        /// (Stimulus::Process), with verb <paramref name="a"/> and noun <paramref name="b"/>.</summary>
        void Shout(Creature c, string text, int a, int b);
        /// <summary>Told before the creature hears a sentence (LinguisticFaculty::HearSentence,
        /// which the core runs itself): every stimulus calls it, with its sentence ("" for
        /// most), verb and noun. For hosts that want to watch; it changes nothing.</summary>
        void HearSentence(Creature c, long from, string sentence, int verb, int noun);

        // --- the creature's body -------------------------------------------------------------
        /// <summary>The type of the room the head's centre is in, or -1. Types 8 and 9 are
        /// water: the "air quality" locus is then 0 and the lungs make no oxygen.</summary>
        int GetHeadRoomType(Creature c);
        /// <summary>Agent+0xC4C clear: the agent has been put somewhere (MVSF, MVTO, MVFT, picked up). Agent::Init
        /// sets it, so a NEWC'd creature waits off the map (down foot at -9876, -9876) with its skeletal part of
        /// SkeletalCreature::Update @0042AFF0 (pose, pregnancy, air quality) skipped until its hatch script moves it.</summary>
        bool HasValidPosition(Creature c) => true;
        /// <summary>SkeletalCreature::SetPregnancyStage: the body shows the pregnancy, from the
        /// progesterone level (chemical 48).</summary>
        void SetPregnancyStage(Creature c, float progesterone);
        Vec2 GetNosePosition(Creature c);
        double GetSensoryDistanceFromAgent(Creature c, long agent);
        double DistanceToNearestCreature(Creature c, int sex, int genus);

        // --- agents ----------------------------------------------------------------------------
        bool IsGarbage(long agent);
        bool IsCreature(long agent);
        bool IsPointerAgent(long agent);
        /// <summary>Another creature (for "it" being a creature).</summary>
        Creature? GetCreature(long agent);
        /// <summary>Every creature in the world, in the engine's order
        /// (AgentManager::GetCreatureCollection): a heard name is looked up in it, and a
        /// sentence's creature is its index here.</summary>
        long[] GetCreatureCollection();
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
        int GetSpecies(long agent);
        int TestAttributes(long agent, int mask);
        Vec2 WhereShouldCreaturesPressMe(long agent);
        /// <summary>The point Creature::TrackIt follows (Agent vtable +0x60).</summary>
        Vec2 TrackPoint(long agent);
        bool GetRoomID(long agent, out int room);
        bool CanSee(long viewer, long agent);
        void SetWhetherHighlighted(long agent, bool on, int r, int g, int b);
        int GetCategoryIdOfAgent(long agent);
        int GetCategoryIdFromSmellId(int smell);
        long[] FindBySight(long viewer);
        /// <summary>SensoryFaculty::GetCategoryName: the agent category's name ("" out of range).</summary>
        string GetCategoryName(int category);

        // --- the world -----------------------------------------------------------------------
        long GetSelectedCreature();
        /// <summary>The music's mood and threat (situ 6 and 7).</summary>
        double Mood();
        double Threat();
        bool GetRoomIDForPoint(Vec2 point, out int room);
        float GetRoomProperty(int room, int ca);
        float GetRoomPropertyMinusMyContribution(long agent, out bool found);
        bool HighlightAttention { get; }
        /// <summary>The hand (the pointer agent).</summary>
        long GetPointer();
        /// <summary>Agent::IsTouching(0, 0) on the hand: the agent under it, 0 = none.</summary>
        long PointerIsTouching();
        /// <summary>World::GetUniqueIdentifier: what a creature remembers the hand by.</summary>
        string GetWorldUniqueIdentifier();
        /// <summary>PointerAgent::GetName: the hand's name (CAOS HAND).</summary>
        string GetPointerName();
        /// <summary>A game variable (CAOS GAME) as an integer; 0 if unset. Stimuli read
        /// "engine_synchronous_learning".</summary>
        int GetGameVarInteger(string name);
        /// <summary>A game variable as a float (the multiple-birth chances).</summary>
        float GetGameVarFloat(string name);

        // --- conception (Faculties.Conception) -----------------------------------------------
        /// <summary>The catalogue tag "Moniker Friendly Names &lt;genus + 1&gt;" (genus as in the
        /// genus gene: 0 = norn), or "Moniker Friendly Names" if there is none.</summary>
        string[] GetMonikerFriendlyNames(int genus);
        /// <summary>The 23-character last part of a new moniker (engine: the MD5 of the parents'
        /// monikers, time stamps, agent count, the mouse, a UUID and <paramref name="randomBytes"/>).</summary>
        string GenerateUniqueIdentifier(string mumMoniker, string dadMoniker, byte[] randomBytes);
        /// <summary>Whether a genome file of that moniker exists (a new moniker is drawn again).</summary>
        bool GenomeFileExists(string moniker);
        /// <summary>A child was conceived into genome slot <paramref name="slot"/> (engine: the
        /// genome file is written). The history events follow through <see cref="AddLifeEvent"/>.</summary>
        void Conceived(Creature? mum, int slot, string moniker, byte[] genome, string mumMoniker,
            string dadMoniker, bool identicalTwin);
        /// <summary>A genome file is no longer held by a slot (World::MarkFileForAttic).</summary>
        void MarkGenomeFileForAttic(string moniker);

        // --- history (Faculties.History; the HistoryStore is the world's) --------------------
        /// <summary>CreatureHistory::AddEvent on the history of <paramref name="moniker"/>
        /// (created if there is none, even for ""). The host adds the time stamps.</summary>
        void AddLifeEvent(string moniker, LifeEventType type, string mon1, string mon2);
        /// <summary>The history's genus (HIST GNUS), mutation (HIST MUTE) and crossover
        /// (HIST CROS) counts, set at conception.</summary>
        void SetHistoryGeneticData(string moniker, int genus, int mutations, int crossovers);
        /// <summary>CreatureHistory::GetLifeEvent: event <paramref name="index"/>, or null.</summary>
        (LifeEventType Type, string Mon1, string Mon2)? GetLifeEvent(string moniker, int index);
    }
}
