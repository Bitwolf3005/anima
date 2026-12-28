using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

public sealed partial class C2EWorld
{
    /// <summary>Hearing, sight, touch and the stimulus broadcast.</summary>
    public AgentSenses Senses => _senses ??= new(this);
    AgentSenses? _senses;
    /// <summary>Say and Shout.</summary>
    public CreatureSpeech Speaking => _speaking ??= new(this);
    CreatureSpeech? _speaking;
    /// <summary>GAME variables as the engine reads them, and the moniker friendly names.</summary>
    public GameVars GameVars => _gameVars ??= new(this);
    GameVars? _gameVars;

    // Six host calls the world keeps as a former base class gave them.
    /// <summary>A watch hook only; the core hears the sentence itself.</summary>
    public void HearSentence(Creature c, long from, string sentence, int verb, int noun) { }
    /// <summary>Gap: 0, not <see cref="SelectedCreature"/> (situ 8 never set); kept as it was.</summary>
    public long GetSelectedCreature() => 0;
    /// <summary>Gap: 0, not the music's mood (situ 6); kept as it was.</summary>
    public double Mood() => 0.0;
    /// <summary>Gap: 0, not the music's threat (situ 7); kept as it was.</summary>
    public double Threat() => 0.0;
    public string GenerateUniqueIdentifier(string mumMoniker, string dadMoniker, byte[] randomBytes) =>
        Conception.StandInUniqueIdentifier(mumMoniker, dadMoniker, randomBytes);
    public void SetHistoryGeneticData(string moniker, int genus, int mutations, int crossovers) =>
        HistoryGeneticData[moniker] = (genus, mutations, crossovers);

    public int ExecuteScriptForClassifier(Creature c, int family, int genus, int species, int eventNo)
    {
        // Agent::ExecuteScriptForClassifier @00490F50 with FROM = the creature (faculties.md): 2 when LOCKed
        var me = Get(c.State.Self)!;
        return Scripting!.Of(me).Execute(eventNo, me, EngineValue.Zero, EngineValue.Zero);   // counted by CaosHost.Of's Started hook
    }
    /// <summary>Agent::StopAllScripts @0048B910 stops every VM with no LOCK test (only Agent has it).</summary>
    public void StopAllScripts(Creature c) => ScriptOf(c).StopAll();
    public void ResetAnimationString(Creature c)
    {
        if (Bodies.TryGetValue(c.State.Self, out var b)) ResetAnimationString(b);
    }
    /// <summary>ResetAnimationString @0042F650 on the skeleton: no gait, no POSE/ANIM to re-apply, the pose held.</summary>
    internal static void ResetAnimationString(Body b) { b.WalkDir = 0; b.Anim = ""; b.Skel?.ResetAnimation(); }
    /// <summary>Agent::VmIsRunning @0048B3C0.</summary>
    public bool VmIsRunning(Creature c) => ScriptOf(c).Running;
    /// <summary>The event of the script its VM runs, -1 none (the "doing X" readouts).</summary>
    public int RunningEvent(Creature c) => Get(c.State.Self)?.Script?.RunningEvent ?? -1;
    /// <summary>What it is doing, for the view and reports: the running script's name, "" none.</summary>
    public string Doing(Creature c) => RunningEvent(c) is var ev && ev >= 0 ? Scripts.Name(ev) : "";

    public long GetNearestCreatureOrPointer(Creature c) => Senses.NearestCreatureOrPointer(c);

    public void Broadcast(Stimulus st) => Senses.Broadcast(st);


    /// <summary>SkeletalCreature::Update @0042AFF0: the room at the head part's centre;
    /// without a skeleton (no skeleton data), the old box fraction.</summary>
    public int GetHeadRoomType(Creature c)
    {
        if (Get(c.State.Self) is not Agent a) return -1;
        var (x, y) = Skel(a) is Skeleton s ? ((double)s.HeadCentre.x, (double)s.HeadCentre.y) : (a.CentreX, a.Y + a.H * 0.2);
        return Map.RoomAt(x, y) is Room r ? r.Type : -1;                      // Map::GetRoomType @00519E10
    }
    /// <summary>SkeletalCreature::SetPregnancyStage @0042D450 → Body::SetPregnancyStage @00423400: Body +0x350 =
    /// fistp(progesterone × 3.0L), round half to even (the x87 default). It picks the body's image set and is saved.</summary>
    public void SetPregnancyStage(Creature c, float progesterone)
    {
        if (Bodies.TryGetValue(c.State.Self, out var b))
            b.PregnancyStage = (int)Math.Round((double)progesterone * 3.0, MidpointRounding.ToEven);
    }
    /// <summary>SkeletalCreature::GetNosePosition @0042F5D0 is GetDownFootPosition @0042F660 (+0x139C/+0x13A0):
    /// smells are read in the down foot's room. Without a skeleton, the old box fraction.</summary>
    public Vec2 GetNosePosition(Creature c) =>
        Get(c.State.Self) is not Agent a ? default
        : Skel(a) is Skeleton s ? new Vec2(s.DownX, s.DownY)
        : new Vec2((float)a.CentreX, (float)(a.Y + a.H * 0.25));
    Skeleton? Skel(Agent a) => Bodies.TryGetValue(a.Id, out var b) ? b.Skel : null;
    public double GetSensoryDistanceFromAgent(Creature c, long agent) =>
        Get(c.State.Self) is Agent me && Get(agent) is Agent a ? AgentSenses.Dist(me, a) : 0.0;
    public double DistanceToNearestCreature(Creature c, int sex, int genus) => Senses.DistanceToNearestCreature(c, sex, genus);

    public bool IsGarbage(long agent) => Get(agent) == null;
    public bool IsCreature(long agent) => Get(agent)?.Kind == Kind.Creature;
    public bool IsPointerAgent(long agent) => agent == HandId;
    public Creature? GetCreature(long agent) => IsCreature(agent) ? Creatures[agent] : null;
    public long[] GetCreatureCollection() =>
        Agents.Where(a => a.Kind == Kind.Creature && !a.Garbage && !NewcBuilding.Contains(a.Id)).Select(a => a.Id).ToArray();
    public long GetCarrier(long agent) => Get(agent)?.Carrier ?? 0;
    public partial long GetCarried(long agent) => Bodies.TryGetValue(agent, out var b) && Get(b.Held) != null ? b.Held : 0;
    /// <summary>Agent::GetMovementStatus @0041B360 = +0xB6C (no override), written only by Agent::SetMovementStatus
    /// @004936E0: 4 from Agent::StartCarrying (the hand's carry too: PointerAgent has no StartCarrying), 3 from
    /// Vehicle::StartCarrying; their StopCarrying and ATTR (SetAttributes @00493600) set 2 when ATTR has 32, else 0
    /// (<see cref="Agent.Floating"/>); the PointerAgent ctors (@004AB2A0, @004AB558) store 1 for the pointer itself.</summary>
    public partial int GetMovementStatus(long agent) =>
        agent == HandId ? 1
        : Get(agent) is not Agent a ? 0
        : a.Carrier != 0 ? (Get(a.Carrier)?.Vehicle is Cabin ? 3 : 4)
        : a.Floating ? 2 : 0;

    /// <summary>Agent::IsStopped @0041B290 = +0xC10 for every class (no override; FALL @00453BB0 and SensoryFaculty's
    /// "situ"/"detl" inputs read it). A walking creature on a floor is stopped; only falling clears it.</summary>
    public bool IsStopped(long agent) => !(Get(agent)?.Moving ?? false);
    public Vec2 GetPosition(long agent) => Get(agent) is Agent a ? new Vec2((float)a.X, (float)a.Y) : default;
    public Vec2 GetCentre(long agent) => Get(agent) is Agent a ? new Vec2((float)a.CentreX, (float)a.CentreY) : default;
    public double GetWidth(long agent) => Get(agent)?.W ?? 0.0;
    public double GetHeight(long agent) => Get(agent)?.H ?? 0.0;
    public double GetCAIncrease(long agent) => Get(agent)?.CaRate ?? 0.0;
    public int GetFamily(long agent) => Get(agent)?.Family ?? 0;
    public int GetGenus(long agent) => Get(agent)?.Genus ?? 0;
    public int GetSpecies(long agent) => Get(agent)?.Species ?? 0;
    public int TestAttributes(long agent, int mask) => (Get(agent)?.Attr ?? 0) & mask;
    public Vec2 WhereShouldCreaturesPressMe(long agent) => TrackPoint(agent);
    /// <summary>WhereShouldCreaturesPressMe (AgentFacultyInterface +0x60): Agent's @0048CE70 is the box's
    /// bottom centre for every agent class (X + W·0.5 and Y + H, each one float rounding); the DS hand is a 48x39
    /// box with its top-left at the mouse; SkeletalCreature's @00427C20 is extreme point 0 (+0x13CC, the head's
    /// press point, Skeleton.Layout). A creature without a skeleton (unborn) falls back to its box's top centre.</summary>
    public Vec2 TrackPoint(long agent) => Get(agent) switch
    {
        null => default,
        { Kind: Kind.Hand } h => new Vec2((float)(h.X + 24), (float)(h.Y + 39)),
        { Kind: Kind.Creature } c when Bodies.TryGetValue(c.Id, out var b) && b.Skel is { } s => new Vec2(s.Points[0].x, s.Points[0].y),
        { Kind: Kind.Creature } c => new Vec2((float)c.CentreX, (float)c.Y),
        var a => new Vec2((float)a.CentreX, (float)(a.Y + a.H)),
    };
    public bool GetRoomID(long agent, out int room)
    {
        room = Get(agent) is Agent a && Map.RoomOf(a) is Room r ? r.Id : -1;
        return room >= 0;
    }
    public bool CanSee(long viewer, long agent) => Get(viewer) is Agent v && Senses.CanSee(viewer, agent, RangeOf(v));

    /// <summary>Agent::GetVisualRange @0041B350: the agent's own RNGE (+0xC50, Agent::Init 500, saved), creatures
    /// included; VisualRange without a CAOS side.</summary>
    public double RangeOf(Agent a) => a.Script != null ? a.Range : VisualRange;
    public double GetVisualRange(long agent) => Get(agent) is Agent a ? RangeOf(a) : VisualRange;

    /// <summary>SensoryFaculty::GetCategoryIdOfAgent @00444150: invalid → -1; the override category (CATO, +CB0) if
    /// >= 0, else GetCategoryIdOfClassifier (<see cref="CategoryFor"/>); both are folded into Agent.Category.</summary>
    public int GetCategoryIdOfAgent(long agent) => Get(agent)?.Category ?? -1;
    public int GetCategoryIdFromSmellId(int smell) => Smells.CategoryOf(smell);
    public long[] FindBySight(long viewer) => Senses.FindBySight(viewer);
    public string GetCategoryName(int category) =>
        category >= 0 && category < 40 ? CategoryNames[category] : "";

    public bool GetRoomIDForPoint(Vec2 p, out int room)
    {
        room = Map.RoomAt(p.X, p.Y)?.Id ?? -1;
        return room >= 0;
    }
    public float GetRoomProperty(int room, int ca) =>
        room >= 0 && room < Rooms.Count && ca >= 0 && ca < 20 ? Rooms[room].Ca[ca] : 0f;
    public float GetRoomPropertyMinusMyContribution(long agent, out bool found)
    {
        found = false;
        // Map::GetRoomPropertyMinusMyContribution @00519F10 (disasm): only a navigable CA 0..19 in a valid room (else
        // false, value untouched); v = E - GetCAIncrease x 10.0f (no gain) unrounded on the x87 (53 bits), v < 0 → 0,
        // else 1 - 1/(v + 1), stored as float
        if (Get(agent) is not Agent a || !Automata.IsNavigable(a.Ca) || Map.RoomOf(a) is not Room r) return 0f;
        found = true;
        double v = (double)r.Emission[a.Ca] - (double)a.CaRate * 10.0;
        return v >= 0 ? (float)(1.0 - 1.0 / (v + 1.0)) : 0f;
    }
    public long GetPointer() => HandId;
    public string GetWorldUniqueIdentifier() => WorldUid;

    // ------------------------------------------------------------------------------------
    // monikers (AgentManager's lookups)
    // ------------------------------------------------------------------------------------

    /// <summary>The name to show: the creature's own word for itself, else its moniker.</summary>
    public static string NameOf(Creature c)
    {
        string n = c.Linguistic.GetPlatonicWord(LinguisticFaculty.Personal, 0);
        return n.Length != 0 ? n : c.State.Moniker;
    }
    /// <summary>AgentManager::FindCreatureAgentForMoniker @004A22F0: the first creature in ourCreatureCollection (so not
    /// one NEWC is still building) with that moniker; none for "".</summary>
    public Creature? FindCreatureForMoniker(string moniker) =>
        moniker.Length == 0 ? null : CollectionCreatures.FirstOrDefault(x => x.State.Moniker == moniker);
    /// <summary>AgentManager::FindAgentForMoniker @004A2400: whether any agent's GenomeStore has a slot with that
    /// moniker (a creature's slot 0 is its own, then its child slots; an egg's slot 1); none for "".</summary>
    public bool AnyAgentHoldsMoniker(string moniker) => AgentHoldingMoniker(moniker) != null;
    /// <summary>The agent AnyAgentHoldsMoniker found first (CAOS MTOA @0045DF50).</summary>
    public Agent? AgentHoldingMoniker(string moniker) =>
        moniker.Length == 0 ? null : Agents.FirstOrDefault(a => !a.Garbage && (
            a.Kind == Kind.Creature && Creatures.TryGetValue(a.Id, out var c)
                ? c.State.Moniker == moniker || c.Children.Any(s => s.Moniker == moniker)
                : a.Egg?.Moniker == moniker));

    // ------------------------------------------------------------------------------------
    // life events: aging, death, scripts, speech
    // ------------------------------------------------------------------------------------

    public void Aged(Creature c)
    {
        // with a skeleton the box is its bounds, which change only when the deferred reload runs (AgeStageStep)
        if (Get(c.State.Self) is Agent a && !(Bodies.TryGetValue(a.Id, out var b) && b.Skel != null))
        { double cx = a.CentreX; Size(a, c.Life.Stage); a.X = cx - a.W / 2; }
        Note($"{NameOf(c)} is now stage {c.Life.Stage}");
    }
    public void Died(Creature c)
    {
        // SetWhetherDead's first steps (the creature still alive): the carried agent dropped, forced, event 5 FROM the
        // creature; then every creature forgets it (the collection, itself included). The animation is not touched.
        if (Get(c.State.Self) is Agent me && Carrying.GetCarried(me) is Agent held)
        {
            var zero = EngineValue.Zero;
            Carrying.TryToBeDropped(held, me, zero, zero, true);
        }
        foreach (var o in CollectionCreatures) o.RemoveFriendAndFoe(c.State.Self);
        Note($"{NameOf(c)} died");
    }
    /// <summary>Agent::ExecuteScriptForEvent (vtable +8), FROM the creature: 72 from SetWhetherDead @00436820, 58 on
    /// unconsciousness.</summary>
    public void FireScript(Creature c, int eventNo)
    {
        ScriptOf(c).Execute(eventNo, Get(c.State.Self), EngineValue.Zero, EngineValue.Zero);
    }
    public void Say(Creature c, string text) => Speaking.Say(c, text);
    public void Shout(Creature c, string text, int a, int b) => Speaking.Shout(c, text, a, b);

    /// <summary>The creature's own scripting side.</summary>
    internal IAgentScript ScriptOf(Creature c) => Scripting!.Of(Get(c.State.Self)!);

    // ------------------------------------------------------------------------------------
    // genetics: monikers, GAME variables, genome files
    // ------------------------------------------------------------------------------------

    public string[] GetMonikerFriendlyNames(int genus) => GameVars.FriendlyNames(genus);
    public int GetGameVarInteger(string name) => GameVars.Integer(name);
    public float GetGameVarFloat(string name) => GameVars.Float(name);
    /// <summary>GenomeStore::FileExists @00426A90: a .gen file of that moniker (a new moniker is drawn again).</summary>
    public bool GenomeFileExists(string moniker) =>
        Files?.GenomeFileExists(moniker) == true;
    public partial void MarkGenomeFileForAttic(string moniker) => Files?.MarkGenomeForAttic(moniker);
    public void Conceived(Creature? mum, int slot, string moniker, byte[] genome, string mumMoniker,
        string dadMoniker, bool identicalTwin)
    {
        Files?.WriteGenome(moniker, genome);
        Note($"{mumMoniker} conceived {moniker} with {dadMoniker}{(identicalTwin ? " (identical twin)" : "")}");
    }
}
