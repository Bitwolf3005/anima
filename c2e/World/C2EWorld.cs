using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

/// <summary>
/// The world side of the Docking Station engine, ported: map, agents, physics, smells (cellular
/// automata), the hand and the creatures' bodies. What agents do comes from their CAOS scripts.
///
/// <see cref="RunTick"/> is one world tick (20 a second in the game). Everything that changes
/// is saved by <see cref="WorldFile"/>, so a reloaded world runs on exactly as before.
/// </summary>
public sealed partial class C2EWorld : ICreatureHost, IWorld
{
    // The world's parts: each is a class of its own, made on first use.
    /// <summary>The cellular automata on the map's rooms: the smell field and the other CAs (<see cref="Engine.Automata"/>).</summary>
    public Automata Automata => _automata ??= new(this);
    Automata? _automata;

    /// <summary>Who carries what: pick up, drop, vehicles' passengers, pick-up points (<see cref="Engine.Carrying"/>).</summary>
    public Carrying Carrying => _carrying ??= new(this);
    Carrying? _carrying;

    public Floaters Floaters => _floaters ??= new(this);
    Floaters? _floaters;

    public const long HandId = 2;

    /// <summary>The creatures' cores by agent id, in the order they were added.</summary>
    public readonly Dictionary<long, Creature> Creatures = new();
    /// <summary>The creature history events per moniker (CreatureHistory's event list; the rest is in <see cref="HistoryStore"/>).</summary>
    public readonly Dictionary<string, List<(LifeEventType Type, string Mon1, string Mon2)>> Histories = new();
    /// <summary>Per moniker: HIST GNUS, HIST MUTE, HIST CROS (set at conception).</summary>
    public readonly Dictionary<string, (int Genus, int Mutations, int Crossovers)> HistoryGeneticData = new();
    /// <summary>The visual range of an agent with no scripting side (and one past it: no creature found).</summary>
    public float VisualRange = 500f;

    public uint Tick;
    // IWorld: explicit where C2E's own members have the name with a C2E type.
    uint IWorld.Tick => Tick;
    IEnumerable<IAgent> IWorld.Agents => Agents;
    IAgent? IWorld.Find(long id) => Get(id);
    void IWorld.Kill(IAgent a) => Kill(a.AsAgent());
    IScripting? IWorld.Scripting => Scripting;
    IEngineSettings? IWorld.Settings => Settings;
    /// <summary>App+0x10c, ETIK: engine loop iterations since start (App::UpdateApp @0054E000 increments it once per pass).</summary>
    public int EngineTicks;
    /// <summary>App+0x148/+0x14c: the time stamp of the last UpdateApp pass and the gap to the one before it in ms (RACE).</summary>
    int _lastStamp = Environment.TickCount;
    public int LastTickGap;
    /// <summary>The world's RandQD1 state (CAOS RAND and creature planes share it, as in DS; the
    /// creatures' core keeps its own). Saved.</summary>
    public uint Idum;
    public long NextId = 1000;
    /// <summary>The UNID CAOS reads for the hand (our fixed <see cref="HandId"/>): a loaded save's pointer keeps its own.</summary>
    public int PointerUnid = (int)HandId;

    /// <summary>AgentManager::CreateUniqueAgentID @004A27D0: the next UNID; past 0x7FFFFFFF it starts again at 1.</summary>
    public long NewUnid()
    {
        long id = NextId++;
        if (NextId >= 0x80000000L) NextId = 1;
        return id;
    }
    public EngineState Engine;
    /// <summary>World::GetWorldName (+0x7B2C) and GetUniqueIdentifier (+0x7B4C): from the C2E save when imported.</summary>
    public string WorldName = "terrarium", WorldUid = "terrarium";
    /// <summary>WEBB: the last URL a script asked to open (nothing is launched here).</summary>
    public string? LastWebUrl;
    /// <summary>Agent::ourAgentProfilerTicks (UpdateAllAgents rounds since DBG: CPRO).</summary>
    public int ProfilerTicks;
    /// <summary>World+0x7BB4: base names of the files PRAY IMPO moved into the world's Porch folder (MoveFileToPorch).</summary>
    public readonly List<string> PorchFiles = new();
    /// <summary>World+0x7B74, saved: the bootstrap folders this world has installed, sorted.</summary>
    public readonly List<string> InstalledFolders = [];
    /// <summary>The world folder's engine_no_auxiliary_bootstrap_0/1 files (0 = DS, 1 = C3; -1 = not written yet):
    /// non-zero keeps that directory's folders from counting as new.</summary>
    public readonly int[] NoAuxBootstrap = [-1, -1];
    /// <summary>GetRealWorldTime @005619C0: time(NULL). Replaceable for reproducible runs.</summary>
    public Func<int> RealWorldTime = () => (int)DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public readonly List<Agent> Agents = new();
    /// <summary>The hand's port wiring and this tick's port lines (<see cref="Engine.Wires"/>).</summary>
    public Wires Wires => _wires ??= new(this);
    Wires? _wires;
    /// <summary>The pointer's own state: mouse, hotspot, hover, PURE/MOUS, name, hand-holding (<see cref="Engine.Pointer"/>).</summary>
    /// <summary>The layers plugged into this world, e.g. the C2E layer; each higher layer looks for
    /// its own kind here by type (the CAOS bindings for <c>ICaosLayer</c>). Per world, no statics.</summary>
    public readonly List<object> Layers = [];
    public Pointer Pointer => _pointer ??= new(this);
    /// <summary>engine-netbabel.dll's state (<see cref="NetState"/>).</summary>
    public NetState Net => _net ??= new(this);
    NetState? _net;
    Pointer? _pointer;
    public HitTests Hits => _hits ??= new(this);
    HitTests? _hits;
    /// <summary>The keyboard focus: the focused entry text part, its keys and characters (<see cref="Engine.KeyboardFocus"/>).</summary>
    public KeyboardFocus Focus => _focus ??= new(this);
    KeyboardFocus? _focus;
    /// <summary>The main and remote cameras (<see cref="Engine.Cameras"/>).</summary>
    public CameraSet Cameras => _cameras ??= new(this);
    CameraSet? _cameras;

    /// <summary>World::SetSelectedCreature @005206B0 (CAOS NORN; KillAgent @004A1190 with null when the selected
    /// creature dies, before Trash): set it, then queue event 120 for every agent (ExecuteScriptOnAllAgentsDeferred,
    /// FROM null, P1 the new selection, P2 integer 0). No "same as before" test.</summary>
    public void SetSelectedCreature(long id)
    {
        SelectedCreature = id;
        if (Scripting == null) return;
        var sel = id != 0 ? Get(id) : null;
        Scripting.ExecuteOnAllDeferred(120, null, EngineValue.Of(sel), EngineValue.Zero);
    }
    /// <summary>Messages (CAOS MESG WRIT) wait for the next tick, as in the engine.</summary>
    public readonly List<(long To, int Msg, long From, int P1, int P2)> Messages = new();
    readonly Dictionary<long, Agent> _byId = new();
    /// <summary>Each metaroom's current background (a <c>.blk</c> name, MetaRoom's background string), by id.</summary>
    public readonly Dictionary<int, string> MetaroomBackground = new();
    /// <summary>LINK/DOOR on the running map: link list and room weights (<see cref="Engine.MapLinks"/>).</summary>
    public MapLinks MapLinks => _mapLinks ??= new(CaDoors);
    MapLinks? _mapLinks;
    /// <summary>AgentManager's smell to category table, CACL (<see cref="SmellClassifier"/>).</summary>
    public SmellClassifier Smells => _smells ??= new(this);
    SmellClassifier? _smells;
    /// <summary>The map a bootstrap script builds (MAPK/ADDM/ADDR, <see cref="Engine.MapEditor"/>).</summary>
    public MapEditor MapEditor => _mapEditor ??= new(this);
    MapEditor? _mapEditor;
    /// <summary>MMSC / RMSC music tracks by metaroom id / <see cref="Room.MapId"/> (Map::SetMetaRoomTrack, SetRoomTrack).</summary>
    public readonly Dictionary<int, string> MetaTrack = new(), RoomTrack = new();
    /// <summary>DMAP: whether the main camera shows its map image (MainCamera +0xF8 object, flag +0x14). Not drawn.</summary>
    public bool MapImageEnabled;
    public bool HasMap => MapEditor.Builder != null;
    /// <summary>What only a C2E save keeps of the world header (JSON; <see cref="SaveExport"/>), for writing it back.</summary>
    public string SaveKept = "";
    public (float Gain, float Loss, float Diff, float SqrtDiff)[] CaRates = new (float, float, float, float)[16 * 20];
    /// <summary>A DS map's CA index at tick 0 (Map +5b24 in the save it came from): on a map, tick
    /// t's update (odd t) is CA (CaPhase0 + t / 2) % 20.</summary>
    public int CaPhase0;
    /// <summary>Where placements without a height look for a floor (below this y).</summary>
    public double StartX = 600, StartY = 0;

    // statistics (saved, so that a reloaded run reports the same)
    public long FruitEaten, FoodEaten, FruitGrown, SeedsEaten, ScriptBites;
    public readonly long[] ScriptsStarted = new long[128];
    /// <summary>The hand's selected creature (CAOS NORN, World::SetSelectedCreature); 0 = none. Nothing in the
    /// terrarium reads it beyond scripts; saved (World::Write @0051E6C0 after the CA fields; WorldFile v39), imported from a C2E save.</summary>
    public long SelectedCreature;
    /// <summary>World+0x7ABC, CAOS WPAU (Command_WPAU @004691D0: value == 1): World::TaskSwitcher @0051F630 then skips the
    /// world tick and the CA update (agents, messages and the music still run). Saved (World::Write; WorldFile v42).</summary>
    public bool WorldPaused;
    /// <summary>DBG: PAWS/PLAY (SetGameTicking @00478D40): false stops RunTick (the ticker thread's tick messages). CAOS run from
    /// outside still executes.</summary>
    public bool GameTicking = true;
    /// <summary>theDebugLog: DBG: OUTS/OUTV append, DBG: POLL writes every line plus a newline and empties it.</summary>
    public readonly List<string> DebugLog = new();
    /// <summary>DisplayEngine+0x58, CAOS WDOW r-value (@004627D0: == 1). App state, not saved: DS starts it from user.cfg
    /// "FullScreen" (0 in the install), so windowed. The terrarium has no window; only the flag and event 123 are kept.</summary>
    public bool FullScreen;

    /// <summary>The Camera::Flip @0057A470 effect a camera move asked for (1 FlipScreenHorizontally, 2 Burst), taken by
    /// the window; presentation only, not saved.</summary>
    public int ScreenTransition;
    internal void Flip(int transition) { if (transition is 1 or 2) ScreenTransition = transition; }
    /// <summary>App+0x15, set by the WDOW command (@004627C0); MainWindowProc @00477D70 acts on it at the next window
    /// message, between ticks (ours: at the end of the tick, see <see cref="ToggleFullScreen"/>).</summary>
    public bool FullScreenToggle;
    /// <summary>CAOS MUTE (@00462DF0 → World::MuteSoundManagers @0051FFB0): bit 1 = the sound manager faded out, bit 2 =
    /// the music one (SoundManager+0x364, set by FadeOut @005350A0, cleared by FadeIn @005350D0). App state, not saved;
    /// both start faded in. The terrarium plays no sound, so only the bits are kept.</summary>
    public int Mute;
    /// <summary>CAOS VOLM 0: SoundManager+0x358 (SetVolume @00535050, GetVolume @00535090; ctor @00532950: 0). App state, not saved.
    /// FadeOut/FadeIn touch only the playing volume +0x35C, not this.</summary>
    public int SfxVolume;

    /// <summary>GetLimbData's static buffer @0060E098 (x0, y0, x1, y1 × 16 frames), process state in DS (not in its
    /// saves): <see cref="Skeleton.Built"/> reads and leaves it. Ours is saved (WorldFile v40) so a reload changes nothing.</summary>
    public readonly byte[] LimbBuffer = new byte[64];

    /// <summary>The creature body of agent <paramref name="id"/> (null: not a creature, or none yet): the engine's only way
    /// to a creature's SkeletalCreature overrides (<see cref="IAgentBody"/>; implemented on the creature side).</summary>
    public partial IAgentBody? BodyOf(long id);
    /// <summary>The sweep drops a dead creature's body (creature side).</summary>
    partial void ForgetBody(long id);

    /// <summary>VISI @00457370 → vtable +0x60 Visibility → EntityImage::Visible @00578170 → Camera::Visible
    /// @0057B830: the image rect (x, y, x+w, y+h) overlaps the main camera's view rect, edges included. The
    /// argument (all cameras) is dropped by MainCamera::Visible; SHOW, camera shy and metarooms play no part.
    /// Agent::Visibility @0048EB90 tests its one image; CompoundAgent::Visibility @004A5860 → CompoundPart::Visibility
    /// @004A6D80: any part's current image. A creature with a skeleton: SkeletalCreature::Visibility @0042DF60, its
    /// body, limb, ear and hair images (<see cref="Skeleton.Images"/>); without one, its box.</summary>
    public bool Visible(Agent a)
    {
        if (Cameras.Rect is not [int l, int t, int r, int b]) return false;
        bool On(double x, double y, double w, double h) => l <= x + w && x <= r && t <= y + h && y <= b;
        if (a.Scripted && a.Script != null && !a.Simple && a.Parts.Count > 0 && a.Kind != Kind.Creature)
            return a.Parts.Values.Any(p => Files!.Sprite(p.Sprite) is var fr && p.First + p.Image < fr.Length
                                           && On(Math.Round(a.X + p.RelX), Math.Round(a.Y + p.RelY), fr[p.First + p.Image].W, fr[p.First + p.Image].H));
        if (a.Kind == Kind.Creature && BodyOf(a.Id) is { HasSkeleton: true } bd)
            return bd.Images().Any(i => On(i.x, i.y, i.w, i.h));
        return On(Math.Round(a.X), Math.Round(a.Y), a.W, a.H);
    }

    /// <summary>Not saved: the last lines of what happened, for people.</summary>
    public readonly List<string> Log = new();
    /// <summary>Not saved: lines ever added to <see cref="Log"/>, so a view can send only new ones.</summary>
    public long LogCount;
    /// <summary>Not saved: what each creature last said and when, for speech bubbles.</summary>
    public readonly Dictionary<long, (string Text, uint Tick)> LastSaid = new();

    // --- the catalogue (Docking Station.catalogue) -------------------------------------------
    public static readonly string[] CategoryNames =
    {
        "self", "hand", "door", "seed", "plant", "weed", "leaf", "flower", "fruit", "manky",
        "detritus", "food", "button", "bug", "pest", "critter", "beast", "nest", "animal egg",
        "weather", "bad", "toy", "incubator", "dispenser", "tool", "potion", "elevator",
        "teleporter", "machinery", "creature egg", "norn home", "grendel home", "ettin home",
        "gadget", "portal", "vehicle", "norn", "grendel", "ettin", "something",
    };
    /// <summary>"Category Representative Algorithms".</summary>
    public static readonly int[] Algorithms =
    {
        0, 0, 0, 4, 0, 0, 0, 0, 4, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0,
    };

    /// <summary>The engine-bug switches a new world starts with (<c>--quirk name=fix</c>); none = DS.</summary>
    public static readonly Quirks DefaultQuirks = new Quirks();

    public C2EWorld(uint seed)
    {
        Engine = new EngineState(seed);
        Engine.Quirks.Bits = DefaultQuirks.Bits;       // --quirk; a save brings its own
        Idum = seed ^ 0x9E3779B9u;                     // apart from the core's stream (EngineState seeds with seed)
        CrtHoldRand = seed;
        VisualRange = 500f;
    }


    /// <summary>A new DS world before its bootstrap: the engine's own map (<see cref="MapEditor.NewWorld"/>), which
    /// DS's !map.cos then builds up, and the hand. Creatures placed without a script go to the ship map's start point.</summary>
    public static C2EWorld NewC2EWorld(uint seed, string background)
    {
        var w = new C2EWorld(seed);
        w.MapEditor.NewWorld(background);
        (w.StartX, w.StartY) = (750, 9676);
        w.AddHand();
        return w;
    }

    void AddHand() => Add(new Agent { Id = HandId, Kind = Kind.Hand, Family = 2, Genus = 1, Species = 1, Category = 1,
                                      X = -1000, Y = 0, W = 1, H = 1, Attr = 16 });

    /// <summary>A world on a DS map (<see cref="SavedMap"/>, from <c>SaveExport.Map</c>): the rooms'
    /// floors, ceilings, types and CA values, the doors and links with their saved CA weights, the
    /// CA rate table, the room grid for <see cref="PhysicsCore"/>. Only the hand is in it.</summary>
    public static C2EWorld FromMap(uint seed, SavedMap map)
    {
        var w = new C2EWorld(seed);
        w.LoadMap(map);
        w.AddHand();
        return w;
    }

    /// <summary>App::DoRefreshFromGameVariables @0054FB20 (via RefreshFromGameVariables @00550DF0, called by App::Init,
    /// World::Load and CAOS RGAM). World::GetGameVar @005204B0 is the map's operator[], so each of these GAME variables
    /// exists afterwards; a new one (CAOSVar's zero-on-next-read flag) becomes integer 0. Only
    /// "engine_SkeletonUpdateDoubleSpeed" (App+0x99) feeds the simulation here: CAOSVar::Get @00503230 copies the raw
    /// value word, so any non-zero int or float bits count. The rest are stored by DS for presentation or the pointer
    /// (+0xA0 plane_for_lines: int only, 0 → 9998; +0x114 playAllSoundsAtMaximumLevel; +0xA8 usemidimusicsystem; +0xA4
    /// creature_pickup_status: int only; +0x140/+0x144 port line warns/snaps: float only); of these, plane_for_lines and the
    /// pickup status are modelled.</summary>
    public void RefreshFromGameVariables()
    {
        if (Settings is not { } game) return;
        foreach (string n in (string[])["engine_plane_for_lines", "engine_playAllSoundsAtMaximumLevel",
                     "engine_SkeletonUpdateDoubleSpeed", "engine_usemidimusicsystem", "engine_creature_pickup_status",
                     "engine_distance_before_port_line_warns", "engine_distance_before_port_line_snaps"])
            game.Get(n);
        var v = game.Get("engine_SkeletonUpdateDoubleSpeed");
        SkeletonDoubleSpeed = v.Kind switch
        {
            ValueKind.Int => v.Int != 0,
            ValueKind.Float => BitConverter.SingleToInt32Bits(v.Float) != 0,
            ValueKind.Agent => v.Agent != null,
            _ => true,   // a string: the word holds DS's string pointer (not checked live)
        };
        if (game.Get("engine_creature_pickup_status") is { Kind: ValueKind.Int } ps) Carrying.CreaturePickupStatus = ps.Int;
        Lines.Plane = game.Get("engine_plane_for_lines") is { Kind: ValueKind.Int, Int: not 0 } pl ? pl.Int : 9998;
        // the calendar (DoRefreshFromGameVariables @00520F20; GetGameVar makes a missing one int 0): a day or season
        // length that is not an int is set to int 0; a zero length keeps the field and blocks the days-per-year update.
        // A non-int season count goes through another CAOSVar virtual (+0x14) first: read as 0 here (approx).
        int CalVar(string n, bool setInt)
        {
            var cv = game.Get(n);
            if (cv.Kind == ValueKind.Int) return cv.Int;
            if (setInt) game.Set(n, EngineValue.Zero);
            return 0;
        }
        int dm = CalVar("engine_LengthOfDayInMinutes", true);
        int ds = CalVar("engine_LengthOfSeasonInDays", true);
        int ns = CalVar("engine_NumberOfSeasons", false);
        Calendar.Refresh(dm, ds, ns);
    }

    /// <summary>The calendar (seasons, day length; SEAN, TIME, HIST SEAN etc.).</summary>
    public readonly Calendar Calendar = new();

    /// <summary>The input buffer, mouse position and keys held (InputManager, App+0xB8).</summary>
    public readonly InputManager Input = new();

    internal string Describe(Agent a) => a.Kind == Kind.Creature ? Creatures[a.Id].State.Moniker : a.Kind.ToString().ToLowerInvariant();

    public void Note(string s)
    {
        Log.Add($"{Tick}: {s}");
        LogCount++;
        if (Log.Count > 200) Log.RemoveAt(0);
    }
}
