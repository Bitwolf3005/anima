using Anima.C2E.Life.Faculties;
using Anima.C2E.Life.Hosts;

namespace Anima.C2E.World;

public sealed partial class C2EWorld
{
    /// <summary>The creatures' bodies and what moves them.</summary>
    public CreatureBodies Bodies => _bodies ??= new(this);
    CreatureBodies? _bodies;

    public partial IAgentBody? BodyOf(long id) => Bodies.TryGetValue(id, out var b) ? b : null;
    partial void ForgetBody(long id) => Bodies.Remove(id);

    /// <summary>Creature::SetupDefaults' static <c>ourNextUpdateTickOffsetToUse</c>: each creature
    /// constructed takes it as its +E30 phase, then it goes round 0-3. A process-wide static in DS (so a load assigns
    /// phases in archive order, from 0 in a freshly started engine with an empty Startup world); per world here.</summary>
    public int NextUpdatePhase;

    /// <summary>What a new creature is built from: brain, biochemistry, faculty slots. Classic DS by
    /// default; a lab world sets its own before adding creatures. Loaded creatures stay classic.</summary>
    public CreatureDesign Design = CreatureDesign.Classic;


    public Creature AddCreature(byte[] genome, int sex, double x, string name, string? moniker = null, bool born = true,
                                int family = 4, int variant = 0, bool newc = false)
    {
        long id = NewUnid();
        if (sex != 1 && sex != 2) sex = Rand(1, 2);                // a native creature with sex 0: either (NEWC draws its own)
        // Creature::Construct @00419C30: the classifier = (family, the genome's genus gene + 1, sex); the
        // variant filters the genes (Genome ctor)
        var c = new Creature(genome, sex, variant, id, Engine, this, genus: genome[16] + 1, species: sex, design: Design);
        c.State.Family = (byte)family;
        c.UpdatePhase = NextUpdatePhase;                            // Creature::SetupDefaults: +E30 round robin
        NextUpdatePhase = (NextUpdatePhase + 1) & 3;
        Array.Copy(Algorithms, c.Sensory.Algorithms, 40);
        Array.Copy(Smells.Categories, c.Motor.SmellCategories, 20);
        c.State.Moniker = moniker ?? name.ToLowerInvariant();
        // Construct @00419C30: the moniker's history record (GetCreatureHistory: "" is the dummy) gets gender (+0x20)
        // and variant (+0x28)
        { var hr = HistoryStore.GetCreatureHistory(c.State.Moniker); hr.Gender = sex; hr.Variant = variant; }
        // an egg hatches nameless, as in DS (newc, no HIST NAME); NameOf then shows the moniker
        if (name.Length != 0) c.Linguistic.SetWord(LinguisticFaculty.Personal, 0, name, c.Life.Stage, false, Engine.Speech);
        Creatures[id] = c;
        // BHVR: game "c3_creature_bhvr" 15 (activate 1 and 2, deactivate, hit; not pick up)
        var a = new Agent { Id = id, Kind = Kind.Creature, Family = c.State.Family, Genus = c.State.Genus,
                            Species = c.State.Species, Category = CreatureCategory(c),
                            Bhvr = 15 };
        a.SetCtorPhysics();                                      // the Agent ctor's defaults (ACCG 0.3, ELAS 100, FRIC 100)
        // Hatched here without DS's hatch script (born): give it what the script sets (DS creatureBreeding.cos 3 4 1 9,
        // lines 138-141: accg/attr/perm from game vars c3_creature_accg 5, c3_creature_attr 198, c3_creature_perm 100;
        // the egg's 3 4 0 1000 sets perm 100 with attr 0). A NEWC'd creature (born false) gets them from that CAOS.
        // Live (door 161 at perm 50): a perm-100 norn stands on the lift-stop floor, a perm-50 one falls through.
        if (born) { a.Attr = 198; a.Perm = 100; a.Accg = 5; }    // the script's ACCG only: ELAS/FRIC keep the ctor's
        // Creature smell: the hatch scripts (DS creatureBreeding.cos 3 4 0 1000 and 3 4 1 9, lines
        // 21-23 / 142-144) run `emit 11+gnus 0.5` on the new creature (norn CA 12, grendel 13,
        // ettin 14); the engine then carries it from room to room like any emitter (Agent::HandleCA,
        // room by Agent::GetRoomID @0048EDB0 = GetCentre, as RoomOf).
        a.Ca = 11 + a.Genus; a.CaRate = 0.5f;
        a.X = x - 25; a.Y = StartY;
        Size(a, c.Life.Stage);
        a.X = x - a.W / 2;
        a.Moving = true;                                            // Agent::Init @0048C950: +0xC10 = 0, not at rest
        // SkeletalCreature::SetupDefaults @004295F0: normal plane (+0x13AC) 100; CreateBodyPart @0042E340 draws the unique
        // plane on the build call that finishes the body (CAOS NEWC: NewcDrawPlane), not at construction
        Add(a, newc ? 100 : null);
        Bodies[id] = new Body { Id = id };
        if (born) { c.Born(); Note($"{NameOf(c)} hatched"); }
        else Bodies.Park(a, c);
        return c;
    }

    /// <summary>MarkValidPositionNow @004937D0.</summary>
    public static void MarkValidPositionNow(Agent a) => a.InvalidPosition = false;

    public bool HasValidPosition(Creature c) => Get(c.State.Self) is not { InvalidPosition: true };

    public bool PrepareForAgeing(Creature c, int nextStage) => Bodies.PrepareForAgeing(c, nextStage);
    private partial void MoveInCabin(Agent a, Agent v, Cabin cc) => Bodies.MoveInCabin(a, v, cc);
    internal partial void WallHit(Creature c, int side) => Bodies.WallHit(c, side);
    public partial void StartHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2) => Bodies.StartHoldingHands(a, from, p1, p2);
    public partial void StopHoldingHands(Agent a, Agent? from, EngineValue p1, EngineValue p2) => Bodies.StopHoldingHands(a, from, p1, p2);

    internal static int CreatureCategory(Creature c) => c.State.Genus >= 1 && c.State.Genus <= 3 ? 35 + c.State.Genus : 36;

    void Size(Agent a, int stage)
    {
        double k = 0.6 + 0.1 * Math.Min(stage, 4);                 // a baby is 60% of an adult
        double bottom = Map.FloorUnder(a.CentreX, a.Y + a.H / 2);
        a.W = Math.Round(50 * k);
        a.H = Math.Round(80 * k);
        a.Y = bottom - a.H;
    }

    /// <summary>The creatures' body art (per world, not process-wide); null: creatures do not walk.</summary>
    public IBodyArt? BodyArt;

    /// <summary>The body art from that install folder (and Creatures 3 beside it), shared by the worlds of that folder;
    /// none if the folder has no Body Data or Images. Set before any creature is loaded.</summary>
    public void UseBodyArt(string installDir) => BodyArt = BodySprites.For(installDir);
}
