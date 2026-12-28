using System;
using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Genetics;
using BrainT = Anima.C2E.Life.Brain.Brain;
using BioT = Anima.C2E.Life.Biochemistry.Biochemistry;

namespace Anima.C2E.Life{
    /// <summary>
    /// A creature without an engine: its genome, the nine faculties and the loci that join
    /// them. Build one from a genome, then call <see cref="Update"/> once per world tick; it
    /// runs the faculties every fourth tick, as Creature::OwnUpdate @00418FF0 does. Everything
    /// outside the creature comes from the <see cref="ICreatureHost"/>.
    /// </summary>
    public sealed class Creature : IFacultyServices
    {
        public readonly EngineState Engine;
        public readonly ICreatureHost Host;
        public readonly byte[] GenomeData;

        public readonly CreatureState State = new CreatureState();
        // the faculties, in update order (Creature+D2C)
        public readonly SensoryFaculty Sensory = new SensoryFaculty();
        public readonly IBrain Brain;
        public readonly MotorFaculty Motor = new MotorFaculty();
        public readonly LinguisticFaculty Linguistic = new LinguisticFaculty();
        public readonly IBiochemistry Biochemistry;
        public readonly ReproductiveFaculty Reproductive = new ReproductiveFaculty();
        public readonly ExpressiveFaculty Expressive = new ExpressiveFaculty();
        public readonly MusicFaculty Music = new MusicFaculty();
        public readonly LifeFaculty Life = new LifeFaculty();

        /// <summary>The classic brain's internals (lobes, tracts, instincts), for the tools that need them: BRN: ops,
        /// the inspector, saves, save export. Throws for another brain.</summary>
        public BrainT ClassicBrain => Brain as BrainT
            ?? throw new System.NotSupportedException("this needs the classic brain; the creature has " + Brain.GetType().Name);
        /// <summary>The classic biochemistry's internals (organs, reactions, decay rates), for saves, save export and
        /// the inspector. Throws for another biochemistry.</summary>
        public BioT ClassicBiochemistry => Biochemistry as BioT
            ?? throw new System.NotSupportedException("this needs the classic biochemistry; the creature has " + Biochemistry.GetType().Name);
        public bool HasClassicBrain => Brain is BrainT;
        public bool HasClassicBiochemistry => Biochemistry is BioT;

        /// <summary>The update slots (Creature+D2C), from the <see cref="CreatureDesign"/>: by default the
        /// faculties above, with the brain and biochemistry through <see cref="BrainFaculty"/> and
        /// <see cref="BiochemistryFaculty"/>. Indexed by the <c>*Slot</c> constants.</summary>
        public readonly IFaculty[] Slots;
        public const int SensorySlot = 0, BrainSlot = 1, MotorSlot = 2, LinguisticSlot = 3, BiochemistrySlot = 4,
                         ReproductiveSlot = 5, ExpressiveSlot = 6, MusicSlot = 7, LifeSlot = 8, SlotCount = 9;

        /// <summary>The classic slots for this creature (<see cref="CreatureDesign.Faculties"/>'s default); a design that
        /// replaces one slot can take these and swap that one.</summary>
        public IFaculty[] ClassicFaculties() => new IFaculty[]
        {
            Sensory, new BrainFaculty(Brain), Motor, Linguistic, new BiochemistryFaculty(Biochemistry),
            Reproductive, Expressive, Music, Life,
        };

        /// <summary>The brain as an update slot (its <see cref="IBrain.Active"/> is the slot's).</summary>
        public sealed class BrainFaculty(IBrain brain) : IFaculty
        {
            public bool Active { get => brain.Active; set => brain.Active = value; }
            public void Update(Creature c) => brain.Update(c.Engine);
        }

        /// <summary>The biochemistry as an update slot (its <see cref="IBiochemistry.Active"/> is the slot's).</summary>
        public sealed class BiochemistryFaculty(IBiochemistry bio) : IFaculty
        {
            public bool Active { get => bio.Active; set => bio.Active = value; }
            public void Update(Creature c) => bio.Update();
        }

        /// <summary>What the faculties call: <see cref="ServicesOverride"/> or the creature itself.</summary>
        public IFacultyServices Services => ServicesOverride ?? this;

        /// <summary>SkeletalCreature: 256 pose strings (16 bytes) and 16 gaits (92 bytes).</summary>
        public readonly byte[][] Poses = new byte[256][];
        public readonly byte[][] Gaits = new byte[16][];

        /// <summary>Creature+E30: the faculties run on world ticks where tick % 4 equals this.</summary>
        public int UpdatePhase;
        /// <summary>Genome slots 1..n: the children being carried (Faculties.Conception).</summary>
        public readonly System.Collections.Generic.List<Faculties.ChildSlot> Children =
            new System.Collections.Generic.List<Faculties.ChildSlot>();
        /// <summary>Genome slot 1: the moniker of the child being carried ("" = not pregnant).</summary>
        public string ChildMoniker
        {
            get => Children.Count > 0 ? Children[0].Moniker : "";
            set
            {
                if (Children.Count == 0) Children.Add(new Faculties.ChildSlot());
                Children[0].Moniker = value;
            }
        }

        /// <summary>For checks: the services the faculties get in <see cref="Update"/>
        /// (normally the creature itself).</summary>
        public IFacultyServices? ServicesOverride;
        /// <summary>For checks: called before each faculty step of <see cref="Update"/> (its
        /// index in update order) and with 8 after the last.</summary>
        public System.Action<int>? StepHook;

        /// <summary>For checks: replaces <see cref="GetLocusAddress"/> during expression.</summary>
        public LocusResolver? LocusResolverOverride;

        [System.ThreadStatic] static bool _restoring;

        /// <summary>An empty creature for <see cref="CreatureSerializer.Load(System.IO.Stream, EngineState, ICreatureHost, long?)"/> to fill.</summary>
        internal static Creature ForRestore(byte[] genome, long self, EngineState engine, ICreatureHost host)
        {
            _restoring = true;
            try { return new Creature(genome, 0, 0, self, engine, host); }
            finally { _restoring = false; }
        }

        public Creature(byte[] genome, int sex, int variant, long self, EngineState engine,
                        ICreatureHost host, int genus = 1, int species = 0,
                        LocusResolver? locusResolverOverride = null, bool initFaculties = true,
                        CreatureDesign? design = null)
        {
            LocusResolverOverride = locusResolverOverride;
            GenomeData = genome;
            Engine = engine;
            design ??= CreatureDesign.Classic;
            Brain = design.NewBrain();
            Biochemistry = design.NewBiochemistry();
            if (Biochemistry is BioT bio) bio.Quirks = engine.Quirks;
            Slots = design.Faculties(this);
            if (Slots.Length != SlotCount)
                throw new System.ArgumentException($"a creature design gives {SlotCount} faculty slots, not {Slots.Length}");
            Host = host;
            State.Self = self;
            State.Genus = (byte)genus;
            State.Species = (ushort)species;
            Life.Sex = sex;
            Life.Variant = variant;
            Brain.Chemicals = Biochemistry.Concentrations;
            for (int i = 0; i < 256; i++) Poses[i] = Expression.DefaultPose();
            for (int i = 0; i < 16; i++) Gaits[i] = Expression.DefaultGait();
            if (_restoring) return;
            // Creature::Init @004197A0: each faculty's Init (the baby words draw random
            // numbers), then the stage-0 expression
            // (initFaculties false: for checks that start the expression at a known seed)
            if (initFaculties) Linguistic.Init(genus, engine);
            Express(0);
            // SensoryFaculty::PostInit: one friend-or-foe slot per forf neuron but the last
            int forf = Brain.GetLobeSize("forf") - 1;
            while (Sensory.Friends.Count < forf)
            {
                Sensory.Friends.Add(0);
                Sensory.FriendMonikers.Add("");
                Sensory.FriendLastSeen.Add(0);
            }
        }

        // ------------------------------------------------------------------------------------
        // gene expression
        // ------------------------------------------------------------------------------------

        /// <summary>One expression pass, as when the creature is created (stage 0) or ages
        /// (Creature::ReadFromGenome @0041A1B0): the faculties in array order (the brain's
        /// init rules see the chemicals as they were before this pass's concentration genes),
        /// then the genus gene, then SkeletalCreature's poses and gaits.</summary>
        public void Express(int stage)
        {
            Genome G() => new Genome(GenomeData, Life.Sex, Life.Variant, stage);
            LocusResolver resolve = LocusResolverOverride ?? GetLocusAddress;
            Expression.ReadSensory(Sensory, G());
            Brain.ReadFromGenome(G(), Engine);
            Biochemistry.ReadFromGenome(G(), resolve, State.Invalid);
            Expression.ReadExpressive(Expressive, G());
            Expression.ReadGenus(State, G());
            Expression.ReadPosesGaits(Poses, Gaits, G());
        }

        /// <summary>
        /// Creature::GetLocusAddress @0041A4B0 and SkeletalCreature's @004288E0: the faculties
        /// first (brain: organ 0, a neuron state; motor, reproductive and life: their own
        /// loci), then the creature's own. Anything else is the dummy locus. Kind 0 is a
        /// receptor, 1 an emitter.
        /// </summary>
        public LocusRef GetLocusAddress(int kind, int organ, int tissue, int locus)
        {
            if (organ == 0)
            {
                // Brain::GetLocusAddress @004021F0
                return Brain.TryGetLocus(tissue, locus, out LocusRef r) ? r : State.Invalid;
            }
            if (organ != 1) return State.Invalid;
            bool rec = kind == 0;
            switch (tissue)
            {
                case 0:                                              // somatic
                    if (rec && locus >= 0 && locus < 7) return Life.Ageing[locus];
                    if (!rec && locus == 0) return State.MuscleEnergyUsed;
                    break;
                case 1:                                              // circulatory
                    if (locus >= 0 && locus < 32) return State.Floating[locus];
                    break;
                case 2:                                              // reproductive
                    if (rec)
                    {
                        switch (locus)
                        {
                            case 0: return Reproductive.BecomeFertile;
                            case 1: return Reproductive.ReceptiveToSperm;
                            case 2: return Reproductive.ChanceOfMutation;
                            case 3: return Reproductive.DegreeOfMutation;
                        }
                    }
                    else
                    {
                        switch (locus)
                        {
                            case 0: return Reproductive.IAmFertile;
                            case 1: return Reproductive.IAmPregnant;
                            case 2: return Reproductive.BecomeFertile;
                            case 3: return Reproductive.ReceptiveToSperm;
                            case 4: return Reproductive.ChanceOfMutation;
                            case 5: return Reproductive.DegreeOfMutation;
                        }
                    }
                    break;
                case 3:                                              // immune
                    if (locus == 0) return Life.Die;
                    break;
                case 4:                                              // sensorimotor
                    if (rec)
                    {
                        if (locus >= 0 && locus < 8) return Motor.Actions[locus];
                        if (locus >= 8 && locus < 24) return State.Gaits[locus - 8];
                    }
                    else
                    {
                        if (locus == 1) return Life.Asleep;
                        if (locus >= 14 && locus < 22) return Motor.Actions[locus - 14];
                        if (locus == 0) return State.PermanentlyActive;
                        if (locus == 5) return State.Crowdedness;
                        if (locus == 9) return State.AirQuality;
                        if (locus >= 22 && locus < 38) return State.Gaits[locus - 22];
                        if (locus == 10) return State.SlopeUp;
                        if (locus == 11) return State.SlopeDown;
                    }
                    break;
                case 5:                                              // drive levels
                    if (locus >= 0 && locus < 20) return State.Drives[locus];
                    break;
            }
            return State.Invalid;
        }

        // ------------------------------------------------------------------------------------
        // the update
        // ------------------------------------------------------------------------------------

        /// <summary>Creature::OwnUpdate @00418FF0 and then SkeletalCreature::Update's pregnancy/air part, for a host
        /// with no pose step between them (the checks). The terrarium calls <see cref="OwnUpdate"/>, its pose step,
        /// then <see cref="SkeletalTail"/>, in DS's order.</summary>
        public void Update(uint tick)
        {
            OwnUpdate(tick);
            SkeletalTail(tick);
        }

        /// <summary>Creature::OwnUpdate @00418FF0: on the creature's phase (+A90 % 4 == +E30), unless dead
        /// (LifeFaculty +0x3C = 5), TrackIt, the active faculties in order, then crowdedness (+0xE28).</summary>
        public void OwnUpdate(uint tick)
        {
            if ((int)(tick % 4) != UpdatePhase) return;
            if (Life.State == LifeState.Dead) return;
            TrackIt();
            // the slots in order; the hook numbers the eight traced steps (music, an empty function in DS, has none:
            // 0-6 are slots 0-6, 7 is life)
            for (int i = 0; i < SlotCount; i++)
            {
                IFaculty f = Slots[i];
                if (!f.Active) continue;
                if (i != MusicSlot) StepHook?.Invoke(i == LifeSlot ? 7 : i);
                f.Update(this);
            }
            StepHook?.Invoke(8);
            State.Crowdedness.Value = 0f;
            float v = Host.GetRoomPropertyMinusMyContribution(State.Self, out bool found);
            if (found) State.Crowdedness.Value = v;
        }

        /// <summary>CreatureHandlers::Command_STEP @0045AFE0: one faculty's Update (vtable +0x1C) at once, whether
        /// active or not and whatever the phase or life state. Slots 0..8 as in <see cref="OwnUpdate"/>; slot 7 (music)
        /// is an empty function, 8 is the life faculty. Out of range does nothing.</summary>
        public void StepFaculty(int i)
        {
            if (i >= 0 && i < SlotCount) Slots[i].Update(this);
        }

        /// <summary>SkeletalCreature::Update @0042AFF0's last part, after the pose step: on the same phase, unless
        /// dead or off the map (+0xC4C), the pregnancy stage and the air quality (+0xE24) at the head's centre.</summary>
        public void SkeletalTail(uint tick)
        {
            if ((int)(tick % 4) != UpdatePhase) return;
            if (Life.State == LifeState.Dead || !Host.HasValidPosition(this)) return;
            Host.SetPregnancyStage(this, Biochemistry.Concentrations[48]);   // GetProgesteroneLevel @00442190 (chemical 0x30)
            State.AirQuality.Value = 1f;
            int type = Host.GetHeadRoomType(this);
            if (type == 8 || type == 9) State.AirQuality.Value = 0f;         // under water
        }

        /// <summary>LifeFaculty::SetState @00436B50.</summary>
        public void SetLifeState(LifeState s)
        {
            LifeState old = Life.State;
            if (s == old) return;
            if (old == LifeState.Alive)
            {
                Motor.Decision = -1;
                State.Introspective = true;
                ResetAnimationString();                     // SetIntrospective @0041B480, ResetAnimationString @0042F650
            }
            if (s == LifeState.Unconscious)
            {
                Host.StopAllScripts(this);
                Host.FireScript(this, 0x3A);
            }
            if ((old == LifeState.Asleep || old == LifeState.Dreaming) && s == LifeState.Alive)
            {
                Motor.Involuntary = -1;
                Host.StopAllScripts(this);
            }
            else if (s == LifeState.Dreaming) Brain.SetWhetherToProcessInstincts(true, Engine);
            if (old == LifeState.Dreaming) Brain.SetWhetherToProcessInstincts(false, Engine);
            Life.State = s;
        }

        // ------------------------------------------------------------------------------------
        // IFacultyServices: other faculties, the creature itself, and the host
        // ------------------------------------------------------------------------------------

        public void SetInput(string lobe, int neuron, float value) => Brain.SetInput(lobe, neuron, value);
        public int GetWinningId(string lobe) => Brain.GetWinningId(lobe);
        public double GetNeuronState(string lobe, int neuron, int state) => Brain.GetNeuronState(lobe, neuron, state);
        public bool BrainActive => Brain.Active;
        public void SetChemical(int chemical, float value) => Biochemistry.SetChemical(chemical, value);
        /// <summary>Creature::GetDriveLevel @004190F0 (disasm): -1.0 outside 0..19.</summary>
        public double GetDriveLevel(int drive) => drive is >= 0 and < 20 ? State.Drives[drive].Value : -1.0;

        public void ReadFromGenome() => Express(Life.Stage);
        public bool PrepareForAgeing(int nextStage) => Host.PrepareForAgeing(this, nextStage);
        /// <summary>LifeFaculty::SendAgeEvent @00436FC0 adds the "aged" history event (type 4, no
        /// monikers); the host's part (body size) follows.</summary>
        public void SendAgeEvent()
        {
            Host.AddLifeEvent(State.Moniker, LifeEventType.Aged, "", "");
            Host.Aged(this);
        }

        /// <summary>LifeFaculty::SetWhetherDead @00436820 (disasm): what it carries (GetCarried, +4 subobject +0x6C) gets
        /// TryToBeDropped(itself, 0, 0, forced) and SensoryFaculty::RemoveFromAllFriendAndFoe @00446F50 (every creature in
        /// the collection, itself too) — both in Host.Died —; then SetState(5), StopAllScripts (+0x24), event 72 FROM
        /// itself (+8), SkeletalCreature::SetEyeState(0) @0042F5C0 (+0x7B0), and the "died" history event (type 7).</summary>
        public void SetWhetherDead(bool dead)
        {
            if (!dead || Life.State == LifeState.Dead) return;
            Host.Died(this);
            SetLifeState(LifeState.Dead);
            Host.StopAllScripts(this);
            Host.FireScript(this, 0x48);                   // ExecuteScriptForEvent(72) (vtable +8), FROM itself
            State.EyeState = 0;
            Host.AddLifeEvent(State.Moniker, LifeEventType.Died, "", "");
        }

        /// <summary>ReproductiveFaculty::IsPregnant @00441960: genome slot 1 holds a moniker.</summary>
        public bool IsPregnant() => ChildMoniker.Length != 0;

        /// <summary>Creature::TrackIt @00418BD0.</summary>
        public void TrackIt()
        {
            long it = State.It;
            if (it == 0) return;
            if (Host.IsGarbage(it)) { State.It = 0; return; }
            State.ItPosition = Host.TrackPoint(it);
        }

        Creature? Other(long c) => c == State.Self ? this : Host.GetCreature(c);
        /// <summary>Creature::GetShortMoniker @0041B4E0: genome slot 0's moniker, at most 32 chars (substr 0, 0x20).</summary>
        public string GetShortMoniker(long c) => Other(c)?.State.Moniker is string m ? (m.Length > 32 ? m[..32] : m) : "";
        public string GetMotherMoniker(long c) => Other(c)?.State.MotherMoniker ?? "";
        public string GetFatherMoniker(long c) => Other(c)?.State.FatherMoniker ?? "";   // @0041B700: the stored string
        public int GetCreatureSex(long c) => Other(c)?.Life.Sex ?? 0;
        public double GetSensoryDistanceFromAgent(long agent) => Host.GetSensoryDistanceFromAgent(this, agent);
        public Vec2 GetNosePosition() => Host.GetNosePosition(this);

        public int ExecuteScriptForClassifier(int family, int genus, int species, int eventNo) =>
            Host.ExecuteScriptForClassifier(this, family, genus, species, eventNo);
        public void StopAllScripts() => Host.StopAllScripts(this);
        public void ResetAnimationString(CreatureState c) { c.Animation = ""; Host.ResetAnimationString(this); }
        public void ResetAnimationString() => ResetAnimationString(State);
        public bool VmIsRunning() => Host.VmIsRunning(this);

        public long GetNearestCreatureOrPointer() => Host.GetNearestCreatureOrPointer(this);
        public void SayWhatDoing(int urge) => Linguistic.SayWhatDoing(this, Motor, Engine);
        public void ExpressNeed(int drive, int urge) => Linguistic.ExpressNeed(this, drive, urge, Engine);
        public void ExpressOpinion(long about, int urge) => Linguistic.ExpressOpinion(this, State, about, urge, Engine);
        public void Say(string text) => Host.Say(this, text);
        public void Shout(string text, int a, int b) => Host.Shout(this, text, a, b);
        public double GetChemical(int chemical) => Biochemistry.Concentrations[chemical];
        public bool IsPointerAgent(long a) => Host.IsPointerAgent(a);
        public string GetCreaturePlatonicWord(long c, int list, int index) =>
            Other(c)?.Linguistic.GetPlatonicWord(list, index) ?? "";
        public string GetCreatureWord(long c, int list, int index) =>
            Other(c)?.Linguistic.GetWord(list, index) ?? "";
        public float GetCreatureWordStrength(long c, int list, int index) =>
            Other(c)?.Linguistic.GetWordStrength(list, index) ?? 0f;   // LinguisticFaculty::GetWordStrength @00437D20
        public long[] GetCreatureCollection() => Host.GetCreatureCollection();

        public bool IsGarbage(long a) => Host.IsGarbage(a);
        public bool IsCreature(long a) => Host.IsCreature(a);
        public long GetCarrier(long a) => Host.GetCarrier(a);
        public long GetCarried(long a) => Host.GetCarried(a);
        public int GetMovementStatus(long a) => Host.GetMovementStatus(a);
        public bool IsStopped(long a) => Host.IsStopped(a);
        public Vec2 GetPosition(long a) => Host.GetPosition(a);
        public Vec2 GetCentre(long a) => Host.GetCentre(a);
        public double GetWidth(long a) => Host.GetWidth(a);
        public double GetHeight(long a) => Host.GetHeight(a);
        public double GetCAIncrease(long a) => Host.GetCAIncrease(a);
        public double GetVisualRange(long a) => Host.GetVisualRange(a);
        public int GetFamily(long a) => Host.GetFamily(a);
        public int GetGenus(long a) => Host.GetGenus(a);
        public int TestAttributes(long a, int mask) => Host.TestAttributes(a, mask);
        public Vec2 WhereShouldCreaturesPressMe(long a) => Host.WhereShouldCreaturesPressMe(a);
        public bool GetRoomID(long a, out int room) => Host.GetRoomID(a, out room);
        public bool CanSee(long viewer, long a) => Host.CanSee(viewer, a);
        public void SetWhetherHighlighted(long a, bool on, int r, int g, int b) => Host.SetWhetherHighlighted(a, on, r, g, b);
        public long GetSelectedCreature() => Host.GetSelectedCreature();
        public double DistanceToNearestCreature(int sex, int genus) => Host.DistanceToNearestCreature(this, sex, genus);
        public double Mood() => Host.Mood();
        public double Threat() => Host.Threat();
        public bool GetRoomIDForPoint(Vec2 p, out int room) => Host.GetRoomIDForPoint(p, out room);
        public float GetRoomProperty(int room, int ca) => Host.GetRoomProperty(room, ca);
        public float GetRoomPropertyMinusMyContribution(long a) => Host.GetRoomPropertyMinusMyContribution(a, out _);
        public int GetCategoryIdOfAgent(long a) => Host.GetCategoryIdOfAgent(a);
        public int GetCategoryIdFromSmellId(int smell) => Host.GetCategoryIdFromSmellId(smell);
        public long[] FindBySight(long viewer) => Host.FindBySight(viewer);
        public bool HighlightAttention => Host.HighlightAttention;

        public void AddChemical(int chemical, float amount) => Biochemistry.AddChemical(chemical, amount);

        public string GetPlatonicWord(int list, int index) =>
            list >= 0 && list < Linguistic.Words.Length && index >= 0 && index < Linguistic.Words[list].Count
                ? Linguistic.Words[list][index].Platonic : "";

        /// <summary>LifeFaculty::SetWhetherAsleep @00436AE0.</summary>
        public void SetWhetherAsleep(bool asleep)
        {
            LifeState s = Life.State;
            if (s == LifeState.Dead || s == LifeState.Zombie) return;
            if (asleep || s == LifeState.Asleep || s == LifeState.Dreaming)
                SetLifeState(asleep ? LifeState.Asleep : LifeState.Alive);
        }

        /// <summary>LifeFaculty::SetWhetherZombie @00436A80 (CAOS ZOMB): not when dead; zombie, or back to
        /// alive only from zombie, through SetState (leaving Alive clears the decision and makes it
        /// introspective, so a zombie's '?' poses don't turn).</summary>
        public void SetWhetherZombie(bool on)
        {
            LifeState s = Life.State;
            if (s != LifeState.Dead && (on || s == LifeState.Zombie))
                SetLifeState(on ? LifeState.Zombie : LifeState.Alive);
        }

        /// <summary>LifeFaculty::SetWhetherUnconscious @00436AB0 (CAOS UNCS): not when dead or zombie;
        /// unconscious, or back to alive only from unconscious.</summary>
        public void SetWhetherUnconscious(bool on)
        {
            LifeState s = Life.State;
            if (s != LifeState.Dead && s != LifeState.Zombie && (on || s == LifeState.Unconscious))
                SetLifeState(on ? LifeState.Unconscious : LifeState.Alive);
        }

        /// <summary>LifeFaculty::SetWhetherDreaming @00436B20 (CAOS DREA): dreaming from any state
        /// but dead or zombie; false takes a dreaming creature back to asleep.</summary>
        public void SetWhetherDreaming(bool dreaming)
        {
            LifeState s = Life.State;
            if (s == LifeState.Dead || s == LifeState.Zombie) return;
            if (dreaming || s == LifeState.Dreaming)
                SetLifeState(dreaming ? LifeState.Dreaming : LifeState.Asleep);
        }

        /// <summary>CAOS MATE on this (male) creature: ReproductiveFaculty::DonateSperm to "it".</summary>
        public void DonateSperm() => Faculties.Conception.DonateSperm(this);

        /// <summary>CAOS BORN: LifeFaculty::SetProperlyBorn (age starts ticking, history
        /// events). False if already born (the engine's CAOS run error).</summary>
        public bool Born() => Faculties.History.Born(this);

        /// <summary>CAOS GENE MOVE out of this creature's slot <paramref name="slot"/> (1..n)
        /// into an agent that is not a creature (an egg): the slot is emptied.</summary>
        public Faculties.ChildSlot TakeGenomeSlot(int slot) => Faculties.History.TakeSlot(Children, slot);

        /// <summary>CAOS GENE MOVE into this creature's slot <paramref name="slot"/> (1..n) from
        /// another creature's slot.</summary>
        public void MoveGenomeSlotFrom(int slot, Creature src, int srcSlot) =>
            Faculties.History.MoveSlotFrom(Children, slot, src.Children, srcSlot, Host);

        public void HearSentence(long from, string sentence, int verb, int noun)
        {
            Host.HearSentence(this, from, sentence, verb, noun);
            Linguistic.HearSentence(this, State, Life, Motor, Engine, from, sentence, verb, noun);
        }
        public void StimulateFrom(long from, int gene) =>
            Sensory.Stimulate(this, State, Life, Motor, from, gene, -1, 1f, false);
        /// <summary>CAOS DRIV on this creature (see <see cref="Faculties.SensoryFaculty.Drive"/>).</summary>
        public void Drive(int drive, float amount, long from, int scriptEvent) =>
            Sensory.Drive(this, State, Life, Motor, drive, amount, scriptEvent, from);
        public int PayAttentionToCreature(long creature) => Sensory.PayAttentionToCreature(this, State.Self, Life, creature);
        public int PayAttentionToAgent(long agent) => Sensory.PayAttentionToAgent(this, State, Life, Engine, agent);
        public long GetKnownAgent(int category) =>
            category >= 0 && category < Sensory.Known.Length ? Sensory.Known[category] : 0;
        public Anima.C2E.Life.Brain.Knowledge GetKnowledge(int drive) => Brain.GetKnowledge(drive);
        public long PointerIsTouching() => Host.PointerIsTouching();
        public string GetCategoryName(int category) => Host.GetCategoryName(category);
        public int GetGameVarInteger(string name) => Host.GetGameVarInteger(name);
        public long GetPointer() => Host.GetPointer();

        // ------------------------------------------------------------------------------------
        // stimuli
        // ------------------------------------------------------------------------------------

        /// <summary>
        /// A stimulus reaches this creature (what Stimulus::Process @00433FF0 does for each
        /// creature that hears, sees or touches the sender, or for the one it is written to).
        /// A stimulus with a <see cref="Stimulus.Gene"/> uses that stimulus gene
        /// (SensoryFaculty::Stimulate @00444240); otherwise the stimulus itself is applied
        /// (@004444D0). It is not changed. For a broadcast URGE the host sets
        /// <see cref="Stimulus.Noun"/> to the sender's category first, as Process does.
        /// </summary>
        public void Stimulate(Stimulus st)
        {
            if (st.Gene >= 0)
                Sensory.Stimulate(this, State, Life, Motor, MotorFaculty.Live(this, st.From), st.Gene,
                                  st.Event, st.Multiplier, st.NoLearning);
            else
            {
                Sensory.Observer?.Invoke(-1, st.From, st.Event);
                Sensory.Stimulate(this, State, Life, Motor, st.Clone());
            }
        }

        /// <summary>CAOS STIM WRIT: stimulus gene <paramref name="gene"/> from
        /// <paramref name="from"/> (0 = nobody: no learning), sent by a script with event
        /// number <paramref name="scriptEvent"/>.</summary>
        public void Stimulate(int gene, float strength, long from = 0, int scriptEvent = -1) =>
            Stimulate(Stimulus.FromGene(gene, strength, from, scriptEvent));

        // friend-or-foe memory (SensoryFaculty, through this creature's services)
        public void ClearSeenFriendsOrFoes() => Sensory.ClearSeenFriendsOrFoes(this);
        public void SetSeenFriendOrFoe(long agent) => Sensory.SetSeenFriendOrFoe(this, State, Life, Engine, agent);
        public int AddFriendOrFoe(long agent) => Sensory.AddFriendOrFoe(this, State, Life, Engine, agent);
        public void GetOpinionOfCreature(long agent, out float like, out float other) =>
            Sensory.GetOpinionOfCreature(this, agent, out like, out other);
        /// <summary>Forget an agent (SensoryFaculty::RemoveFriendAndFoe). When a creature
        /// dies, the host calls this on every creature (RemoveFromAllFriendAndFoe).</summary>
        public void RemoveFriendAndFoe(long agent) => Sensory.RemoveFriendAndFoe(agent);
        public LifeState GetCreatureLifeState(long c) => Other(c)?.Life.State ?? LifeState.Alive;
        public string GetMoniker(long c) => Other(c)?.State.Moniker ?? "";
        public string GetWorldUniqueIdentifier() => Host.GetWorldUniqueIdentifier();
        public string GetPointerName() => Host.GetPointerName();
        public bool AssignFriendOrFoeByMoniker(long c, string moniker, long agent)
        {
            Creature? o = Other(c);
            return o != null && o.Sensory.AssignFriendOrFoeByMoniker(moniker, agent, o.Life);
        }
        /// <summary>SensoryFaculty::ResolveFriendAndFoe, which the engine runs when it has read
        /// a creature (Creature::OwnRead): call it after CreatureSerializer.Load, once the
        /// creature is in the host's collection, so that its friend-or-foe slots find their
        /// agents again by moniker.</summary>
        public void ResolveFriendAndFoe() => Sensory.ResolveFriendAndFoe(this, State, Life, Linguistic, Engine);

        /// <summary>SensoryFaculty::SetCreatureActingUponMe @004465E0 (CAOS FORF, which
        /// Command_FORF @0045E190 runs only for a creature or the pointer): if the agent has a
        /// friend-or-foe slot, state 3 of that forf neuron becomes 1.</summary>
        public void SetCreatureActingUponMe(long agent)
        {
            if (agent == 0) return;                                  // AgentHandle::IsInvalid
            int k = Sensory.Friends.IndexOf(agent);
            if (k >= 0) SetNeuronState("forf", k, 3, 1f);
        }

        /// <summary>Brain::SetNeuronState @004022C0 (see <see cref="IBrain.SetNeuronState"/>).</summary>
        public void SetNeuronState(string lobe, int neuron, int state, float v) => Brain.SetNeuronState(lobe, neuron, state, v);
    }
}
